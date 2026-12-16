import { useCallback, useEffect, useState } from "react";
import { ChevronLeft, ChevronRight } from "lucide-react";
import { HOLIDAYS } from "@/lib/holidays";
import { cn } from "@/lib/utils";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { FormDialog, Modal } from "@/components/ui/dialogs";
import { AttachmentsPanel } from "@/components/attachments";
import { Input, Select } from "@/components/ui/input";
import { Badge, PageHeader, Stat, StatGrid, StatusBadge, Tabs, attempt, useTab } from "@/components/ui/kit";
import { live, type PayrollDraftDto } from "@/data/live";
import { PAYROLL_DEMO, employeeName, leaveBalance, payrollDraft } from "@/data/selectors";
import { addTimeEntry, decideLeave, requestOwnLeave, saveEmployee, today, useDb } from "@/data/store";
import type { Employee, LeaveRequest, TimeEntry } from "@/data/types";
import { useActor } from "@/hooks/use-auth";
import { LIVE } from "@/lib/mode";
import { AddToCalendar } from "@/lib/integrations";
import { date, money, plural, qty } from "@/lib/format";

const LEAVE_TYPES = ["Annual", "Personal", "Sick"].map((value) => ({ value, label: value }));

const leavePeriod = (l: LeaveRequest) => `${date(l.start)} – ${date(l.end)}`;

export function MyLeavePage() {
  const db = useDb();
  const { actor } = useActor();
  const [creating, setCreating] = useState(false);
  const employee = db.employees.find((e) => e.id === actor.employeeId);
  if (!employee) return null;
  const balance = leaveBalance(db, employee);
  const columns: Column<LeaveRequest>[] = [
    { header: "No", cell: (l) => l.id, mono: true },
    { header: "Type", cell: (l) => l.type },
    { header: "Period", cell: leavePeriod, mono: true, sort: (l) => l.start },
    { header: "Days", align: "right", mono: true, cell: (l) => l.days },
    { header: "Status", cell: (l) => <StatusBadge status={l.status} /> },
    { header: "Decision note", cell: (l) => l.decisionNote || "—", optional: true },
    {
      header: "Calendar",
      align: "right",
      cell: (l) => (l.status === "Rejected" ? null : <AddToCalendar label="Add" event={{ title: `${l.type} leave${l.status === "Pending" ? " (pending)" : ""}`, details: `Leave request ${l.id} · ${l.days} working days`, start: l.start, end: l.end, allDay: true }} />),
    },
  ];
  return (
    <>
      <PageHeader title="My leave" description="Your requests are recorded against your own employee record." actions={<Button onClick={() => setCreating(true)}><Plus />Request leave</Button>} />
      <StatGrid>
        <Stat label="Annual entitlement" value={plural(balance.entitlement, "day")} />
        <Stat label="Used" value={plural(balance.used, "day")} />
        <Stat label="Awaiting approval" value={plural(balance.pending, "day")} />
        <Stat label="Remaining" value={plural(balance.remaining, "day")} hint="Calculated from approved usage" />
      </StatGrid>
      <Card>
        <CardHeader title="My requests" />
        <DataTable caption="My leave requests" columns={columns} rows={db.leaves.filter((l) => l.employeeId === employee.id)} rowKey={(l) => l.id} emptyTitle="You have no leave requests yet" />
      </Card>
      <FormDialog
        open={creating}
        onClose={() => setCreating(false)}
        title="Leave request"
        description={`Created for ${employee.name}.`}
        fields={[
          { name: "type", label: "Leave type", type: "select", options: LEAVE_TYPES, full: true },
          { name: "start", label: "Start", type: "date", required: true },
          { name: "end", label: "End", type: "date", required: true },
          { name: "note", label: "Note", type: "textarea" },
        ]}
        initial={{ start: today(), end: today() }}
        submitLabel="Submit request"
        success="Your leave request was created."
        onSubmit={(v) => requestOwnLeave({ type: v.type as LeaveRequest["type"], start: v.start, end: v.end, note: v.note.trim() })}
      />
    </>
  );
}

export function HrPage() {
  const db = useDb();
  const { can } = useActor();
  const [tab, setTab] = useTab("employees");
  const [employee, setEmployee] = useState<Employee | "new" | null>(null);
  const [decision, setDecision] = useState<{ leave: LeaveRequest; value: "Approved" | "Rejected" } | null>(null);
  const [addingTime, setAddingTime] = useState(false);
  const [period, setPeriod] = useState(() => (LIVE ? today().slice(0, 7) : "2026-10"));
  const [timeEmployee, setTimeEmployee] = useState("");
  const salary = can("hr.salary");
  const writable = can("hr.write");
  const current = employee && employee !== "new" ? employee : null;
  const [filesFor, setFilesFor] = useState<Employee | null>(null);
  const pending = db.leaves.filter((l) => l.status === "Pending").length;

  const employeeColumns: Column<Employee>[] = [
    { header: "Staff no", cell: (e) => e.id, mono: true, sort: (e) => e.id },
    { header: "Full name", cell: (e) => <span className="font-medium">{e.name}</span>, sort: (e) => e.name },
    { header: "Department", cell: (e) => e.department, sort: (e) => e.department },
    { header: "Title", cell: (e) => e.title, optional: true },
    { header: "Hire date", cell: (e) => date(e.hireDate), mono: true, optional: true },
    { header: "Leave left", align: "right", mono: true, cell: (e) => plural(leaveBalance(db, e).remaining, "day") },
    ...(salary ? [{ header: "Gross salary", align: "right", mono: true, cell: (e) => money(e.salary), sort: (e) => e.salary } satisfies Column<Employee>] : []),
    { header: "Status", cell: (e) => <StatusBadge status={e.active ? "Active" : "Inactive"} /> },
    ...(writable ? [{ header: "", align: "right", cell: (e) => <Button size="sm" variant="ghost" onClick={(ev) => { ev.stopPropagation(); setFilesFor(e); }}>Files</Button>, text: () => "" } satisfies Column<Employee>] : []),
  ];
  const leaveColumns: Column<LeaveRequest>[] = [
    { header: "No", cell: (l) => l.id, mono: true },
    { header: "Employee", cell: (l) => <span className="font-medium">{employeeName(db, l.employeeId)}</span>, sort: (l) => employeeName(db, l.employeeId) },
    { header: "Type", cell: (l) => l.type, optional: true },
    { header: "Period", cell: leavePeriod, mono: true, sort: (l) => l.start },
    { header: "Days", align: "right", mono: true, cell: (l) => l.days },
    { header: "Status", cell: (l) => <StatusBadge status={l.status} /> },
    {
      header: "Actions",
      align: "right",
      cell: (l) =>
        l.status === "Pending" && can("leave.decide") ? (
          <div className="flex justify-end gap-1">
            <Button size="sm" variant="destructive" onClick={() => setDecision({ leave: l, value: "Rejected" })}>Reject</Button>
            <Button size="sm" onClick={() => setDecision({ leave: l, value: "Approved" })}>Approve</Button>
          </div>
        ) : (
          <span className="text-xs text-muted-foreground">{l.decidedBy ?? ""}</span>
        ),
    },
  ];
  const timeColumns: Column<TimeEntry>[] = [
    { header: "Date", cell: (t) => date(t.date), mono: true, sort: (t) => t.date },
    { header: "Employee", cell: (t) => <span className="font-medium">{employeeName(db, t.employeeId)}</span> },
    { header: "Hours", align: "right", mono: true, cell: (t) => qty(t.hours) },
    { header: "Overtime", align: "right", mono: true, cell: (t) => (t.overtime ? qty(t.overtime) : "—"), sort: (t) => t.overtime },
  ];
  const timeRows = db.timeEntries
    .filter((t) => !timeEmployee || t.employeeId === timeEmployee)
    .sort((a, b) => b.date.localeCompare(a.date) || a.employeeId.localeCompare(b.employeeId));
  const payrollColumns: Column<Employee>[] = [
    { header: "Employee", cell: (e) => <span className="font-medium">{e.name}</span> },
    { header: "Gross salary", align: "right", mono: true, cell: (e) => money(e.salary), optional: true },
    { header: "Overtime pay", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.overtimePay) : "—"; }, optional: true },
    { header: "Total gross", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.gross) : "—"; } },
    { header: "Demo deduction", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.deduction) : "—"; }, optional: true },
    { header: "Demo net", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.net) : "—"; } },
    { header: "Status", cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? <Badge>Draft</Badge> : <Badge tone="warn">Not calculable: {d.reason}</Badge>; } },
  ];

  return (
    <>
      <PageHeader
        title="Human resources"
        description="Staff, leave, working time and a sample payroll draft."
        actions={
          <>
            {tab === "employees" && writable && <Button onClick={() => setEmployee("new")}><Plus />New employee</Button>}
            {tab === "time" && writable && <Button onClick={() => setAddingTime(true)}><Plus />Time entry</Button>}
          </>
        }
      />
      <Tabs
        value={tab}
        onChange={setTab}
        tabs={[
          { id: "employees", label: "Staff", count: db.employees.length },
          { id: "leave", label: "Leave requests", count: pending },
          { id: "calendar", label: "Leave calendar" },
          { id: "time", label: "Time & overtime" },
          ...(salary ? [{ id: "payroll", label: "Payroll draft" }] : []),
        ]}
      />
      {tab === "payroll" && salary && (
        <p className="mb-3 rounded-md bg-warn-soft px-3 py-2 text-xs text-warn">
          {LIVE
            ? <>Sample calculation by the ERP server, not an official payroll. Overtime comes from reviewed time entries; the demo deduction is a flat {PAYROLL_DEMO.deductionRate * 100}% of base salary. Every weekday needs reviewed time or approved leave.</>
            : <>Sample calculation, not an official payroll. Uses overtime ×{PAYROLL_DEMO.overtimeMultiplier}, {PAYROLL_DEMO.monthlyHours} hours per month and a flat {PAYROLL_DEMO.deductionRate * 100}% demo deduction.</>}
        </p>
      )}
      <Card>
        {tab === "employees" && <DataTable caption="Staff" columns={employeeColumns} rows={db.employees} rowKey={(e) => e.id} search={(e) => `${e.id} ${e.name} ${e.department}`} searchPlaceholder="Search name, staff no or department" onRowClick={writable ? setEmployee : undefined} />}
        {tab === "calendar" && <LeaveCalendar />}
        {tab === "leave" && <DataTable caption="Leave requests" columns={leaveColumns} rows={db.leaves} rowKey={(l) => l.id} />}
        {tab === "time" && (
          <DataTable
            caption="Time entries"
            columns={timeColumns}
            rows={timeRows}
            rowKey={(t) => t.id}
            toolbar={
              <Select aria-label="Employee" className="w-52" value={timeEmployee} onChange={(e) => setTimeEmployee(e.target.value)}>
                <option value="">All employees</option>
                {db.employees.map((e) => <option key={e.id} value={e.id}>{e.name}</option>)}
              </Select>
            }
          />
        )}
        {tab === "payroll" && salary && LIVE && <LivePayroll employees={db.employees.filter((e) => e.active)} period={period} setPeriod={setPeriod} />}
        {tab === "payroll" && salary && !LIVE && (
          <DataTable
            caption="Payroll draft"
            columns={payrollColumns}
            rows={db.employees.filter((e) => e.active)}
            rowKey={(e) => e.id}
            toolbar={<Input aria-label="Period" type="month" className="w-40" value={period} onChange={(e) => setPeriod(e.target.value)} />}
          />
        )}
      </Card>

      {filesFor && (
        <Modal open wide onClose={() => setFilesFor(null)} title={`Files · ${filesFor.name}`} description="Contracts, certificates and other personnel documents. Each download is recorded in the audit log.">
          <AttachmentsPanel targetType="Employee" targetId={filesFor.id} canEdit={writable} />
        </Modal>
      )}
      <FormDialog
        open={!!employee}
        onClose={() => setEmployee(null)}
        title={current ? "Edit employee" : "New employee"}
        fields={[
          { name: "name", label: "Full name", required: true },
          { name: "department", label: "Department", required: true },
          { name: "title", label: "Title", required: true },
          { name: "hireDate", label: "Hire date", type: "date", required: true },
          { name: "leaveEntitlement", label: "Annual leave (days)", type: "number", min: 0, required: true },
          { name: "salary", label: "Gross salary (₺)", type: "number", min: 0, required: true },
          { name: "active", label: "Status", type: "select", options: [{ value: "true", label: "Active" }, { value: "false", label: "Inactive" }] },
        ]}
        initial={current ? { ...current, salary: String(current.salary), leaveEntitlement: String(current.leaveEntitlement), active: String(current.active) } : { leaveEntitlement: "14", active: "true", hireDate: today() }}
        success="Employee saved."
        onSubmit={(v) => saveEmployee({ id: current?.id, name: v.name.trim(), department: v.department.trim(), title: v.title.trim(), hireDate: v.hireDate, salary: Number(v.salary), leaveEntitlement: Number(v.leaveEntitlement), active: v.active === "true" })}
      />
      <FormDialog
        open={!!decision}
        onClose={() => setDecision(null)}
        title={decision?.value === "Rejected" ? "Reject leave" : "Approve leave"}
        description={decision ? `${employeeName(db, decision.leave.employeeId)} · ${plural(decision.leave.days, "day")}` : undefined}
        fields={[{ name: "note", label: decision?.value === "Rejected" ? "Reason for rejection" : "Note (optional)", type: "textarea", required: decision?.value === "Rejected" }]}
        submitLabel={decision?.value === "Rejected" ? "Reject" : "Approve"}
        danger={decision?.value === "Rejected"}
        success="Decision saved."
        onSubmit={(v) => decision && decideLeave(decision.leave.id, decision.value, v.note)}
      />
      <FormDialog
        open={addingTime}
        onClose={() => setAddingTime(false)}
        title="Time entry"
        fields={[
          { name: "employeeId", label: "Employee", type: "select", full: true, options: db.employees.map((e) => ({ value: e.id, label: e.name })) },
          { name: "date", label: "Date", type: "date", required: true, full: true },
          { name: "hours", label: "Hours worked", type: "number", min: 0, required: true },
          { name: "overtime", label: "Overtime", type: "number", min: 0, required: true },
        ]}
        initial={{ date: today(), hours: "8", overtime: "0" }}
        success="Time entry added."
        onSubmit={(v) => addTimeEntry(v.employeeId, v.date, Number(v.hours), Number(v.overtime))}
      />
    </>
  );
}

/** Live mode: drafts are calculated and stored by the ERP server; each calculation adds a revision. */
function LivePayroll({ employees, period, setPeriod }: { employees: Employee[]; period: string; setPeriod: (value: string) => void }) {
  const [drafts, setDrafts] = useState<Map<string, PayrollDraftDto | null>>(new Map());
  const ids = employees.map((e) => e.id).join(",");
  const load = useCallback(() => {
    live.payrollDrafts(ids ? ids.split(",") : [], period).then(setDrafts, () => setDrafts(new Map()));
  }, [ids, period]);
  useEffect(load, [load]);
  const draft = (e: Employee) => drafts.get(e.id) ?? null;
  const columns: Column<Employee>[] = [
    { header: "Employee", cell: (e) => <span className="font-medium">{e.name}</span> },
    { header: "Base", align: "right", mono: true, cell: (e) => money(draft(e)?.base ?? e.salary), optional: true },
    { header: "Overtime pay", align: "right", mono: true, cell: (e) => (draft(e) ? money(draft(e)!.overtime) : "—"), optional: true },
    { header: "Gross", align: "right", mono: true, cell: (e) => (draft(e) ? money(draft(e)!.gross) : "—") },
    { header: "Demo deduction", align: "right", mono: true, cell: (e) => (draft(e) ? money(draft(e)!.demoDeductions) : "—"), optional: true },
    { header: "Demo net", align: "right", mono: true, cell: (e) => (draft(e) ? money(draft(e)!.net) : "—") },
    { header: "Revision", cell: (e) => (draft(e) ? <Badge>Draft r{draft(e)!.revision}</Badge> : <Badge tone="neutral">Not calculated</Badge>) },
    {
      header: "Actions",
      align: "right",
      cell: (e) => (
        <Button size="sm" variant="outline" onClick={() => attempt(() => live.calculatePayroll(e.id, period, e.salary, PAYROLL_DEMO.deductionRate).then(load), "Payroll draft calculated.")}>
          {draft(e) ? "Recalculate" : "Calculate"}
        </Button>
      ),
    },
  ];
  return (
    <DataTable
      caption="Payroll draft"
      columns={columns}
      rows={employees}
      rowKey={(e) => e.id}
      toolbar={<Input aria-label="Period" type="month" className="w-40" value={period} onChange={(e) => setPeriod(e.target.value)} />}
    />
  );
}

/** Month grid of approved and pending leave per employee, with weekends and public holidays shaded. */
function LeaveCalendar() {
  const db = useDb();
  const [month, setMonth] = useState(today().slice(0, 7));
  const [y, m] = month.split("-").map(Number);
  const days = new Date(y, m, 0).getDate();
  const iso = (d: number) => `${month}-${String(d).padStart(2, "0")}`;
  const shift = (delta: number) => {
    const d = new Date(y, m - 1 + delta, 1);
    setMonth(`${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}`);
  };
  const leaves = db.leaves.filter((l) => l.status !== "Rejected" && l.start <= iso(days) && l.end >= iso(1));
  const employees = db.employees.filter((e) => e.active);
  const holidays = Array.from({ length: days }, (_, i) => iso(i + 1)).filter((d) => HOLIDAYS[d]);
  return (
    <div>
      <div className="flex items-center gap-2 border-b p-2.5">
        <Button variant="outline" size="icon" aria-label="Previous month" onClick={() => shift(-1)}><ChevronLeft /></Button>
        <span className="num w-24 text-center text-[13px] font-medium">{month}</span>
        <Button variant="outline" size="icon" aria-label="Next month" onClick={() => shift(1)}><ChevronRight /></Button>
        <span className="ml-auto flex items-center gap-3 text-xs text-muted-foreground">
          <span className="flex items-center gap-1"><span className="size-3 rounded-sm bg-primary" />Approved</span>
          <span className="flex items-center gap-1"><span className="size-3 rounded-sm bg-warn" />Pending</span>
          <span className="flex items-center gap-1"><span className="size-3 rounded-sm bg-muted" />Weekend / holiday</span>
        </span>
      </div>
      <div className="overflow-x-auto">
        <table className="w-full border-collapse text-[11px]">
          <caption className="sr-only">Leave calendar {month}</caption>
          <thead>
            <tr className="border-b text-muted-foreground">
              <th scope="col" className="sticky left-0 bg-card px-3 py-1.5 text-left font-medium">Employee</th>
              {Array.from({ length: days }, (_, i) => <th key={i} scope="col" className="num w-6 px-0 py-1.5 text-center font-medium">{i + 1}</th>)}
            </tr>
          </thead>
          <tbody>
            {employees.map((e) => (
              <tr key={e.id} className="border-b last:border-b-0">
                <th scope="row" className="sticky left-0 bg-card px-3 py-1 text-left text-[12px] font-medium whitespace-nowrap">{e.name}</th>
                {Array.from({ length: days }, (_, i) => {
                  const d = iso(i + 1);
                  const weekday = new Date(`${d}T12:00:00`).getDay();
                  const off = weekday === 0 || weekday === 6 || !!HOLIDAYS[d];
                  const leave = leaves.find((l) => l.employeeId === e.id && l.start <= d && l.end >= d);
                  return (
                    <td key={i} title={leave ? `${leave.id} · ${leave.type} · ${leave.status}` : HOLIDAYS[d]} className={cn("h-6 border-l p-0", off && "bg-muted")}>
                      {leave && !off && <span className={cn("block h-4 rounded-sm mx-0.5", leave.status === "Approved" ? "bg-primary" : "bg-warn")} aria-label={`${leave.type} leave, ${leave.status}`} />}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {holidays.length > 0 && <p className="border-t px-3 py-2 text-xs text-muted-foreground">Public holidays: {holidays.map((d) => `${date(d)} ${HOLIDAYS[d]}`).join(" · ")}. They are not counted as leave days.</p>}
    </div>
  );
}
