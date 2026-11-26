import { useState } from "react";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { FormDialog } from "@/components/ui/dialogs";
import { Input, Select } from "@/components/ui/input";
import { Badge, PageHeader, Stat, StatGrid, StatusBadge, Tabs, useTab } from "@/components/ui/kit";
import { PAYROLL_DEMO, employeeName, leaveBalance, payrollDraft } from "@/data/selectors";
import { addTimeEntry, decideLeave, requestOwnLeave, saveEmployee, today, useDb } from "@/data/store";
import type { Employee, LeaveRequest, TimeEntry } from "@/data/types";
import { useActor } from "@/hooks/use-auth";
import { date, money, qty } from "@/lib/format";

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
    { header: "No.", cell: (l) => l.id, mono: true },
    { header: "Type", cell: (l) => l.type },
    { header: "Period", cell: leavePeriod, mono: true, sort: (l) => l.start },
    { header: "Day", align: "right", mono: true, cell: (l) => l.days },
    { header: "Status", cell: (l) => <StatusBadge status={l.status} /> },
    { header: "Decision note", cell: (l) => l.decisionNote || "—", optional: true },
  ];
  return (
    <>
      <PageHeader title="My Leave" description="Requests are recorded on your own employee record." actions={<Button onClick={() => setCreating(true)}><Plus />Leave request</Button>} />
      <StatGrid>
        <Stat label="Annual allowance" value={`${balance.entitlement} ${balance.entitlement === 1 ? "day" : "days"}`} />
        <Stat label="Used" value={`${balance.used} ${balance.used === 1 ? "day" : "days"}`} />
        <Stat label="Pending approval" value={`${balance.pending} ${balance.pending === 1 ? "day" : "days"}`} />
        <Stat label="Remaining" value={`${balance.remaining} ${balance.remaining === 1 ? "day" : "days"}`} hint="Calculated from approved leave" />
      </StatGrid>
      <Card>
        <CardHeader title="My requests" />
        <DataTable caption="My leave requests" columns={columns} rows={db.leaves.filter((l) => l.employeeId === employee.id)} rowKey={(l) => l.id} emptyTitle="You have no leave requests yet" />
      </Card>
      <FormDialog
        open={creating}
        onClose={() => setCreating(false)}
        title="Leave request"
        description={`${employee.name} — created on their behalf.`}
        fields={[
          { name: "type", label: "Leave type", type: "select", options: LEAVE_TYPES, full: true },
          { name: "start", label: "Start", type: "date", required: true },
          { name: "end", label: "End", type: "date", required: true },
          { name: "note", label: "Note", type: "textarea" },
        ]}
        initial={{ start: today(), end: today() }}
        submitLabel="Create request"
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
  const [period, setPeriod] = useState("2026-10");
  const [timeEmployee, setTimeEmployee] = useState("");
  const salary = can("hr.salary");
  const writable = can("hr.write");
  const current = employee && employee !== "new" ? employee : null;
  const pending = db.leaves.filter((l) => l.status === "Pending").length;

  const employeeColumns: Column<Employee>[] = [
    { header: "Employee ID", cell: (e) => e.id, mono: true, sort: (e) => e.id },
    { header: "Full name", cell: (e) => <span className="font-medium">{e.name}</span>, sort: (e) => e.name },
    { header: "Department", cell: (e) => e.department, sort: (e) => e.department },
    { header: "Legal name", cell: (e) => e.title, optional: true },
    { header: "Hired", cell: (e) => date(e.hireDate), mono: true, optional: true },
    { header: "Remaining leave", align: "right", mono: true, cell: (e) => `${leaveBalance(db, e).remaining} ${leaveBalance(db, e).remaining === 1 ? "day" : "days"}` },
    ...(salary ? [{ header: "Gross pay", align: "right", mono: true, cell: (e) => money(e.salary), sort: (e) => e.salary } satisfies Column<Employee>] : []),
    { header: "Status", cell: (e) => <StatusBadge status={e.active ? "Active" : "Inactive"} /> },
  ];
  const leaveColumns: Column<LeaveRequest>[] = [
    { header: "No.", cell: (l) => l.id, mono: true },
    { header: "Employee", cell: (l) => <span className="font-medium">{employeeName(db, l.employeeId)}</span>, sort: (l) => employeeName(db, l.employeeId) },
    { header: "Type", cell: (l) => l.type, optional: true },
    { header: "Period", cell: leavePeriod, mono: true, sort: (l) => l.start },
    { header: "Day", align: "right", mono: true, cell: (l) => l.days },
    { header: "Status", cell: (l) => <StatusBadge status={l.status} /> },
    {
      header: "Operation",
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
    { header: "Gross pay", align: "right", mono: true, cell: (e) => money(e.salary), optional: true },
    { header: "Overtime", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.overtimePay) : "—"; }, optional: true },
    { header: "Total gross", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.gross) : "—"; } },
    { header: "Demo deduction", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.deduction) : "—"; }, optional: true },
    { header: "Demo net", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.net) : "—"; } },
    { header: "Status", cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? <Badge>Draft</Badge> : <Badge tone="warn">Not calculable: {d.reason}</Badge>; } },
  ];

  return (
    <>
      <PageHeader
        title="Human Resources"
        description="Employees, leave, time and demo payroll drafts."
        actions={
          <>
            {tab === "employees" && writable && <Button onClick={() => setEmployee("new")}><Plus />New employee</Button>}
            {tab === "time" && writable && <Button onClick={() => setAddingTime(true)}><Plus />Work entry</Button>}
          </>
        }
      />
      <Tabs
        value={tab}
        onChange={setTab}
        tabs={[
          { id: "employees", label: "Employee", count: db.employees.length },
          { id: "leave", label: "Leave requests", count: pending },
          { id: "time", label: "Work and overtime" },
          ...(salary ? [{ id: "payroll", label: "Payroll draft" }] : []),
        ]}
      />
      {tab === "payroll" && salary && (
        <p className="mb-3 rounded-md bg-warn-soft px-3 py-2 text-xs text-warn">
          Demo calculation, not an official payroll. Overtime ×{PAYROLL_DEMO.overtimeMultiplier}, monthly {PAYROLL_DEMO.monthlyHours} hours and a {PAYROLL_DEMO.deductionRate * 100} % flat demo deduction.
        </p>
      )}
      <Card>
        {tab === "employees" && <DataTable caption="Employee" columns={employeeColumns} rows={db.employees} rowKey={(e) => e.id} search={(e) => `${e.id} ${e.name} ${e.department}`} searchPlaceholder="Search name, ID or department" onRowClick={writable ? setEmployee : undefined} />}
        {tab === "leave" && <DataTable caption="Leave requests" columns={leaveColumns} rows={db.leaves} rowKey={(l) => l.id} />}
        {tab === "time" && (
          <DataTable
            caption="Work entries"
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
        {tab === "payroll" && salary && (
          <DataTable
            caption="Payroll draft"
            columns={payrollColumns}
            rows={db.employees.filter((e) => e.active)}
            rowKey={(e) => e.id}
            toolbar={<Input aria-label="Period" type="month" className="w-40" value={period} onChange={(e) => setPeriod(e.target.value)} />}
          />
        )}
      </Card>

      <FormDialog
        open={!!employee}
        onClose={() => setEmployee(null)}
        title={current ? "Edit employee" : "New employee"}
        fields={[
          { name: "name", label: "Full name", required: true },
          { name: "department", label: "Department", required: true },
          { name: "title", label: "Legal name", required: true },
          { name: "hireDate", label: "Hire date", type: "date", required: true },
          { name: "leaveEntitlement", label: "Annual leave (days)", type: "number", min: 0, required: true },
          { name: "salary", label: "Gross pay (₺)", type: "number", min: 0, required: true },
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
        description={decision ? `${employeeName(db, decision.leave.employeeId)} · ${decision.leave.days} days` : undefined}
        fields={[{ name: "note", label: decision?.value === "Rejected" ? "Rejection reason" : "Note (optional)", type: "textarea", required: decision?.value === "Rejected" }]}
        submitLabel={decision?.value === "Rejected" ? "Reject" : "Approve"}
        danger={decision?.value === "Rejected"}
        success="Decision saved."
        onSubmit={(v) => decision && decideLeave(decision.leave.id, decision.value, v.note)}
      />
      <FormDialog
        open={addingTime}
        onClose={() => setAddingTime(false)}
        title="Work entry"
        fields={[
          { name: "employeeId", label: "Employee", type: "select", full: true, options: db.employees.map((e) => ({ value: e.id, label: e.name })) },
          { name: "date", label: "Date", type: "date", required: true, full: true },
          { name: "hours", label: "Working hours", type: "number", min: 0, required: true },
          { name: "overtime", label: "Overtime", type: "number", min: 0, required: true },
        ]}
        initial={{ date: today(), hours: "8", overtime: "0" }}
        success="Work entry added."
        onSubmit={(v) => addTimeEntry(v.employeeId, v.date, Number(v.hours), Number(v.overtime))}
      />
    </>
  );
}
