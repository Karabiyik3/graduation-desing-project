using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

public sealed class HumanResourcesService(ErpDbContext db, TimeProvider time, Notifier notifier)
{
    public async Task<EntityResult> EmployeeAsync(EmployeeInput input, CancellationToken ct)
    {
        Rules.Nonnegative(input.DemoBaseSalary); Rules.Precision(input.DemoBaseSalary, 2);
        Rules.Nonnegative(input.LeaveAllowance); Rules.Precision(input.LeaveAllowance, 2);
        if (input.UserId is not null) Rules.Found(await db.Set<AppUser>().FindAsync([input.UserId.Value], ct));
        var employee = input.Id is null ? new Employee() : Rules.Found(await db.Set<Employee>().FindAsync([input.Id.Value], ct));
        if (input.Id is not null)
        {
            Rules.Version(employee.Version, input.ExpectedVersion);
            var approvedByYear = await db.Set<LeaveRequest>().Where(x => x.EmployeeId == employee.Id && x.Status == "Approved")
                .GroupBy(x => x.StartDate.Year).Select(g => g.Sum(x => x.WorkingDays)).ToArrayAsync(ct);
            Rules.Require(approvedByYear.All(used => used <= input.LeaveAllowance), "allowance_below_usage", "Annual allowance cannot be reduced below already approved usage.", 409);
            if (employee.UserId.HasValue && employee.UserId != input.UserId)
                Rules.Require(!await db.Set<LeaveRequest>().AnyAsync(x => x.EmployeeId == employee.Id, ct) && !await db.Set<TimeEntry>().AnyAsync(x => x.EmployeeId == employee.Id, ct) && !await db.Set<PayrollDraft>().AnyAsync(x => x.EmployeeId == employee.Id, ct),
                    "employee_identity_in_use", "An employee with personal history cannot be reassigned to a different identity.", 409);
        }
        employee.Code = Rules.Text(input.Code, 40); employee.UserId = input.UserId; employee.Name = Rules.Text(input.Name);
        employee.DemoBaseSalary = input.DemoBaseSalary; employee.LeaveAllowance = input.LeaveAllowance; employee.Active = input.Active;
        employee.Department = Rules.OptionalText(input.Department, 80); employee.Title = Rules.OptionalText(input.Title, 80); employee.HireDate = input.HireDate;
        if (input.Id is null) db.Add(employee);
        await db.SaveChangesAsync(ct); return new(employee.Id, employee.Version);
    }

    public async Task<LeaveContext> LeaveContextAsync(Guid employeeId, int year, CancellationToken ct)
    {
        Rules.Require(year is >= 2000 and <= 2200, "invalid_year", "Choose a valid demo year.");
        var employee = Rules.Found(await db.Set<Employee>().FindAsync([employeeId], ct));
        Rules.Require(employee.Active, "inactive_employee", "The employee is inactive.", 403);
        var start = new DateOnly(year, 1, 1); var end = new DateOnly(year, 12, 31);
        var used = await db.Set<LeaveRequest>().Where(x => x.EmployeeId == employeeId && x.Status == "Approved" && x.StartDate >= start && x.EndDate <= end).SumAsync(x => x.WorkingDays, ct);
        return new(employeeId, employee.LeaveAllowance, used, employee.LeaveAllowance - used, year);
    }

    public async Task<LeaveDto> RequestOwnAsync(LeaveInput input, ActorDto actor, CancellationToken ct)
    {
        Rules.Require(actor.EmployeeId.HasValue, "employee_not_linked", "A linked active employee record is required.", 403);
        var days = Rules.WorkingDays(input.StartDate, input.EndDate);
        await db.LockAsync<Employee>([actor.EmployeeId!.Value], ct);
        var context = await LeaveContextAsync(actor.EmployeeId.Value, input.StartDate.Year, ct);
        Rules.Require(days <= context.Remaining, "insufficient_leave", "The request exceeds the remaining approved-leave allowance.");
        Rules.Require(!await db.Set<LeaveRequest>().AnyAsync(x => x.EmployeeId == context.EmployeeId && x.Status != "Rejected" && x.StartDate <= input.EndDate && x.EndDate >= input.StartDate, ct),
            "leave_overlap", "The interval overlaps an existing pending or approved request.", 409);
        var request = new LeaveRequest { EmployeeId = context.EmployeeId, StartDate = input.StartDate, EndDate = input.EndDate, WorkingDays = days, Category = Rules.Text(input.Category, 60), Status = "Pending" };
        db.Add(request);
        notifier.ToCapability(Identity.Capabilities.Hr, "LeaveRequested", $"Leave request from {actor.DisplayName}",
            $"{actor.DisplayName} requested {request.Category} leave from {request.StartDate:dd MMM yyyy} to {request.EndDate:dd MMM yyyy} ({days:0.#} working days).", "/hr?tab=leave");
        await db.SaveChangesAsync(ct); return Dto(request);
    }

    public async Task<LeaveDto> DecideAsync(Guid id, DecisionInput input, Guid actorId, CancellationToken ct)
    {
        var reference = Rules.Found(await db.Set<LeaveRequest>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct));
        await db.LockAsync<Employee>([reference.EmployeeId], ct);
        await db.LockAsync<LeaveRequest>([id], ct);
        var request = Rules.Found(await db.Set<LeaveRequest>().FindAsync([id], ct)); Rules.Version(request.Version, input.ExpectedVersion);
        Rules.Require(request.Status == "Pending", "leave_already_decided", "The leave request is no longer pending.", 409);
        if (input.Approve)
        {
            var context = await LeaveContextAsync(request.EmployeeId, request.StartDate.Year, ct);
            Rules.Require(request.WorkingDays <= context.Remaining, "insufficient_leave", "Approved usage changed; insufficient allowance remains.", 409);
            Rules.Require(!await db.Set<LeaveRequest>().AnyAsync(x => x.Id != id && x.EmployeeId == request.EmployeeId && x.Status == "Approved" && x.StartDate <= request.EndDate && x.EndDate >= request.StartDate, ct),
                "leave_overlap", "The interval overlaps approved leave.", 409);
        }
        request.Status = input.Approve ? "Approved" : "Rejected";
        db.Add(new LeaveDecision { LeaveRequestId = id, ActorId = actorId, Decision = request.Status, Reason = Rules.Text(input.Reason, 500), DecidedAt = time.GetUtcNow() });
        var userId = await db.Set<Employee>().Where(x => x.Id == request.EmployeeId).Select(x => x.UserId).SingleAsync(ct);
        var period = $"{request.StartDate:dd MMM yyyy} – {request.EndDate:dd MMM yyyy}";
        notifier.ToUser(userId, "LeaveDecided", $"Your leave request was {request.Status.ToLowerInvariant()}",
            $"Your {request.Category} leave for {period} was {request.Status.ToLowerInvariant()}.\nNote: {input.Reason}", "/my-leave",
            request.Status == "Approved" ? ("leave.ics", CalendarFile.AllDay(request.Id, $"{request.Category} leave", "Approved in AI Assisted ERP", request.StartDate, request.EndDate, time.GetUtcNow())) : null);
        await db.SaveChangesAsync(ct); return Dto(request);
    }

    public async Task<EntityResult> TimeAsync(TimeInput input, CancellationToken ct)
    {
        Rules.Nonnegative(input.Hours); Rules.Precision(input.Hours, 2); Rules.Nonnegative(input.OvertimeRate); Rules.Precision(input.OvertimeRate, 2);
        Rules.Require(input.Hours <= 24 && input.Kind is "Normal" or "Overtime", "invalid_time_entry", "Choose Normal/Overtime with hours between zero and 24.");
        await db.LockAsync<Employee>([input.EmployeeId], ct);
        var employee = Rules.Found(await db.Set<Employee>().FindAsync([input.EmployeeId], ct));
        Rules.Require(employee.Active, "inactive_employee", "The employee is inactive.");
        var entry = input.Id is null ? new TimeEntry { EmployeeId = employee.Id, Day = input.Day, Kind = input.Kind } : Rules.Found(await db.Set<TimeEntry>().FindAsync([input.Id.Value], ct));
        if (input.Id is not null)
        {
            Rules.Version(entry.Version, input.ExpectedVersion);
            Rules.Require(entry.EmployeeId == employee.Id && entry.Day == input.Day && entry.Kind == input.Kind, "time_identity_changed", "The time entry identity cannot change.");
        }
        var others = await db.Set<TimeEntry>().Where(x => x.EmployeeId == employee.Id && x.Day == input.Day && x.Id != entry.Id).SumAsync(x => x.Hours, ct);
        Rules.Require(others + input.Hours <= 24, "excess_daily_hours", "Total daily hours cannot exceed 24.");
        entry.Hours = input.Hours; entry.OvertimeRate = input.OvertimeRate; entry.Reviewed = input.Reviewed;
        if (input.Id is null) db.Add(entry);
        await db.SaveChangesAsync(ct); return new(entry.Id, entry.Version);
    }

    public async Task<PayrollResult> PayrollAsync(PayrollInput input, CancellationToken ct)
    {
        Rules.Require(DateOnly.TryParseExact(input.Period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first), "invalid_payroll_period", "Use yyyy-MM for the payroll period.");
        Rules.Nonnegative(input.DemoDeductions); Rules.Precision(input.DemoDeductions, 2);
        await db.LockAsync<Employee>([input.EmployeeId], ct);
        var employee = Rules.Found(await db.Set<Employee>().FindAsync([input.EmployeeId], ct)); Rules.Version(employee.Version, input.ExpectedEmployeeVersion);
        Rules.Require(employee.Active, "inactive_employee", "The employee is inactive.");
        var next = first.AddMonths(1);
        var entries = await db.Set<TimeEntry>().Where(x => x.EmployeeId == employee.Id && x.Day >= first && x.Day < next).ToArrayAsync(ct);
        Rules.Require(entries.All(x => x.Reviewed), "unreviewed_payroll_inputs", "Review all time entries for the period first.");
        var leave = await db.Set<LeaveRequest>().Where(x => x.EmployeeId == employee.Id && x.Status == "Approved" && x.StartDate < next && x.EndDate >= first).ToArrayAsync(ct);
        for (var day = first; day < next; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            Rules.Require(entries.Any(x => x.Day == day && x.Kind == "Normal") || leave.Any(x => x.StartDate <= day && x.EndDate >= day),
                "missing_payroll_inputs", "Every weekday needs reviewed normal time or approved leave in this demo policy.");
        }
        var overtime = Rules.Money(entries.Where(x => x.Kind == "Overtime").Sum(x => x.Hours * x.OvertimeRate));
        var gross = employee.DemoBaseSalary + overtime;
        Rules.Require(input.DemoDeductions <= gross, "excess_demo_deductions", "Demo deductions cannot exceed gross pay.");
        var revision = (await db.Set<PayrollDraft>().Where(x => x.EmployeeId == employee.Id && x.Period == input.Period).Select(x => (int?)x.Revision).MaxAsync(ct) ?? 0) + 1;
        var draft = new PayrollDraft { EmployeeId = employee.Id, Period = input.Period, Revision = revision, Base = employee.DemoBaseSalary, Overtime = overtime,
            DemoDeductions = input.DemoDeductions, Gross = gross, SourceSnapshot = JsonSerializer.Serialize(new { label = "Synthetic demo; not official payroll", employeeVersion = employee.Version, employee.DemoBaseSalary,
                timeEntries = entries.Select(x => new { x.Id, x.Version, x.Day, x.Kind, x.Hours, x.OvertimeRate }), approvedLeave = leave.Select(x => new { x.Id, x.Version }), deductions = input.DemoDeductions }) };
        db.Add(draft); await db.SaveChangesAsync(ct);
        return new(draft.Id, revision, draft.Base, overtime, input.DemoDeductions, gross, gross - input.DemoDeductions, "Synthetic demo; not official payroll or payment");
    }

    public static LeaveDto Dto(LeaveRequest request) => new(request.Id, request.EmployeeId, request.StartDate, request.EndDate, request.WorkingDays, request.Category, request.Status, request.Version);
}
