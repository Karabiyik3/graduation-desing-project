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

const LEAVE_TYPES = ["Yıllık", "Mazeret", "Hastalık"].map((value) => ({ value, label: value }));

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
    { header: "Tür", cell: (l) => l.type },
    { header: "Dönem", cell: leavePeriod, mono: true, sort: (l) => l.start },
    { header: "Gün", align: "right", mono: true, cell: (l) => l.days },
    { header: "Durum", cell: (l) => <StatusBadge status={l.status} /> },
    { header: "Karar notu", cell: (l) => l.decisionNote || "—", optional: true },
  ];
  return (
    <>
      <PageHeader title="İzinlerim" description="Talepleriniz kendi personel kaydınıza işlenir." actions={<Button onClick={() => setCreating(true)}><Plus />İzin talebi</Button>} />
      <StatGrid>
        <Stat label="Yıllık hak" value={`${balance.entitlement} gün`} />
        <Stat label="Kullanılan" value={`${balance.used} gün`} />
        <Stat label="Onay bekleyen" value={`${balance.pending} gün`} />
        <Stat label="Kalan" value={`${balance.remaining} gün`} hint="Onaylı kullanımdan hesaplanır" />
      </StatGrid>
      <Card>
        <CardHeader title="Taleplerim" />
        <DataTable caption="İzin taleplerim" columns={columns} rows={db.leaves.filter((l) => l.employeeId === employee.id)} rowKey={(l) => l.id} emptyTitle="Henüz izin talebiniz yok" />
      </Card>
      <FormDialog
        open={creating}
        onClose={() => setCreating(false)}
        title="İzin talebi"
        description={`${employee.name} adına oluşturulur.`}
        fields={[
          { name: "type", label: "İzin türü", type: "select", options: LEAVE_TYPES, full: true },
          { name: "start", label: "Başlangıç", type: "date", required: true },
          { name: "end", label: "Bitiş", type: "date", required: true },
          { name: "note", label: "Not", type: "textarea" },
        ]}
        initial={{ start: today(), end: today() }}
        submitLabel="Talep oluştur"
        success="İzin talebiniz oluşturuldu."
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
  const [decision, setDecision] = useState<{ leave: LeaveRequest; value: "Onaylandı" | "Reddedildi" } | null>(null);
  const [addingTime, setAddingTime] = useState(false);
  const [period, setPeriod] = useState("2026-10");
  const [timeEmployee, setTimeEmployee] = useState("");
  const salary = can("hr.salary");
  const writable = can("hr.write");
  const current = employee && employee !== "new" ? employee : null;
  const pending = db.leaves.filter((l) => l.status === "Bekliyor").length;

  const employeeColumns: Column<Employee>[] = [
    { header: "Sicil", cell: (e) => e.id, mono: true, sort: (e) => e.id },
    { header: "Ad soyad", cell: (e) => <span className="font-medium">{e.name}</span>, sort: (e) => e.name },
    { header: "Departman", cell: (e) => e.department, sort: (e) => e.department },
    { header: "Unvan", cell: (e) => e.title, optional: true },
    { header: "Giriş", cell: (e) => date(e.hireDate), mono: true, optional: true },
    { header: "Kalan izin", align: "right", mono: true, cell: (e) => `${leaveBalance(db, e).remaining} gün` },
    ...(salary ? [{ header: "Brüt ücret", align: "right", mono: true, cell: (e) => money(e.salary), sort: (e) => e.salary } satisfies Column<Employee>] : []),
    { header: "Durum", cell: (e) => <StatusBadge status={e.active ? "Aktif" : "Pasif"} /> },
  ];
  const leaveColumns: Column<LeaveRequest>[] = [
    { header: "No", cell: (l) => l.id, mono: true },
    { header: "Çalışan", cell: (l) => <span className="font-medium">{employeeName(db, l.employeeId)}</span>, sort: (l) => employeeName(db, l.employeeId) },
    { header: "Tür", cell: (l) => l.type, optional: true },
    { header: "Dönem", cell: leavePeriod, mono: true, sort: (l) => l.start },
    { header: "Gün", align: "right", mono: true, cell: (l) => l.days },
    { header: "Durum", cell: (l) => <StatusBadge status={l.status} /> },
    {
      header: "İşlem",
      align: "right",
      cell: (l) =>
        l.status === "Bekliyor" && can("leave.decide") ? (
          <div className="flex justify-end gap-1">
            <Button size="sm" variant="destructive" onClick={() => setDecision({ leave: l, value: "Reddedildi" })}>Reddet</Button>
            <Button size="sm" onClick={() => setDecision({ leave: l, value: "Onaylandı" })}>Onayla</Button>
          </div>
        ) : (
          <span className="text-xs text-muted-foreground">{l.decidedBy ?? ""}</span>
        ),
    },
  ];
  const timeColumns: Column<TimeEntry>[] = [
    { header: "Tarih", cell: (t) => date(t.date), mono: true, sort: (t) => t.date },
    { header: "Çalışan", cell: (t) => <span className="font-medium">{employeeName(db, t.employeeId)}</span> },
    { header: "Saat", align: "right", mono: true, cell: (t) => qty(t.hours) },
    { header: "Fazla mesai", align: "right", mono: true, cell: (t) => (t.overtime ? qty(t.overtime) : "—"), sort: (t) => t.overtime },
  ];
  const timeRows = db.timeEntries
    .filter((t) => !timeEmployee || t.employeeId === timeEmployee)
    .sort((a, b) => b.date.localeCompare(a.date) || a.employeeId.localeCompare(b.employeeId));
  const payrollColumns: Column<Employee>[] = [
    { header: "Çalışan", cell: (e) => <span className="font-medium">{e.name}</span> },
    { header: "Brüt ücret", align: "right", mono: true, cell: (e) => money(e.salary), optional: true },
    { header: "Fazla mesai", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.overtimePay) : "—"; }, optional: true },
    { header: "Toplam brüt", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.gross) : "—"; } },
    { header: "Demo kesinti", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.deduction) : "—"; }, optional: true },
    { header: "Demo net", align: "right", mono: true, cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? money(d.net) : "—"; } },
    { header: "Durum", cell: (e) => { const d = payrollDraft(db, e, period); return d.ok ? <Badge>Taslak</Badge> : <Badge tone="warn">Hesaplanamadı: {d.reason}</Badge>; } },
  ];

  return (
    <>
      <PageHeader
        title="İnsan Kaynakları"
        description="Personel, izin, mesai ve örnek bordro taslağı."
        actions={
          <>
            {tab === "employees" && writable && <Button onClick={() => setEmployee("new")}><Plus />Yeni personel</Button>}
            {tab === "time" && writable && <Button onClick={() => setAddingTime(true)}><Plus />Çalışma kaydı</Button>}
          </>
        }
      />
      <Tabs
        value={tab}
        onChange={setTab}
        tabs={[
          { id: "employees", label: "Personel", count: db.employees.length },
          { id: "leave", label: "İzin talepleri", count: pending },
          { id: "time", label: "Çalışma ve mesai" },
          ...(salary ? [{ id: "payroll", label: "Bordro taslağı" }] : []),
        ]}
      />
      {tab === "payroll" && salary && (
        <p className="mb-3 rounded-md bg-warn-soft px-3 py-2 text-xs text-warn">
          Örnek hesaptır, resmî bordro değildir. Fazla mesai ×{PAYROLL_DEMO.overtimeMultiplier}, aylık {PAYROLL_DEMO.monthlyHours} saat ve %{PAYROLL_DEMO.deductionRate * 100} sabit demo kesinti kullanılır.
        </p>
      )}
      <Card>
        {tab === "employees" && <DataTable caption="Personel" columns={employeeColumns} rows={db.employees} rowKey={(e) => e.id} search={(e) => `${e.id} ${e.name} ${e.department}`} searchPlaceholder="Ad, sicil veya departman ara" onRowClick={writable ? setEmployee : undefined} />}
        {tab === "leave" && <DataTable caption="İzin talepleri" columns={leaveColumns} rows={db.leaves} rowKey={(l) => l.id} />}
        {tab === "time" && (
          <DataTable
            caption="Çalışma kayıtları"
            columns={timeColumns}
            rows={timeRows}
            rowKey={(t) => t.id}
            toolbar={
              <Select aria-label="Çalışan" className="w-52" value={timeEmployee} onChange={(e) => setTimeEmployee(e.target.value)}>
                <option value="">Tüm çalışanlar</option>
                {db.employees.map((e) => <option key={e.id} value={e.id}>{e.name}</option>)}
              </Select>
            }
          />
        )}
        {tab === "payroll" && salary && (
          <DataTable
            caption="Bordro taslağı"
            columns={payrollColumns}
            rows={db.employees.filter((e) => e.active)}
            rowKey={(e) => e.id}
            toolbar={<Input aria-label="Dönem" type="month" className="w-40" value={period} onChange={(e) => setPeriod(e.target.value)} />}
          />
        )}
      </Card>

      <FormDialog
        open={!!employee}
        onClose={() => setEmployee(null)}
        title={current ? "Personeli düzenle" : "Yeni personel"}
        fields={[
          { name: "name", label: "Ad soyad", required: true },
          { name: "department", label: "Departman", required: true },
          { name: "title", label: "Unvan", required: true },
          { name: "hireDate", label: "İşe giriş", type: "date", required: true },
          { name: "leaveEntitlement", label: "Yıllık izin (gün)", type: "number", min: 0, required: true },
          { name: "salary", label: "Brüt ücret (₺)", type: "number", min: 0, required: true },
          { name: "active", label: "Durum", type: "select", options: [{ value: "true", label: "Aktif" }, { value: "false", label: "Pasif" }] },
        ]}
        initial={current ? { ...current, salary: String(current.salary), leaveEntitlement: String(current.leaveEntitlement), active: String(current.active) } : { leaveEntitlement: "14", active: "true", hireDate: today() }}
        success="Personel kaydedildi."
        onSubmit={(v) => saveEmployee({ id: current?.id, name: v.name.trim(), department: v.department.trim(), title: v.title.trim(), hireDate: v.hireDate, salary: Number(v.salary), leaveEntitlement: Number(v.leaveEntitlement), active: v.active === "true" })}
      />
      <FormDialog
        open={!!decision}
        onClose={() => setDecision(null)}
        title={decision?.value === "Reddedildi" ? "İzni reddet" : "İzni onayla"}
        description={decision ? `${employeeName(db, decision.leave.employeeId)} · ${decision.leave.days} gün` : undefined}
        fields={[{ name: "note", label: decision?.value === "Reddedildi" ? "Ret gerekçesi" : "Not (isteğe bağlı)", type: "textarea", required: decision?.value === "Reddedildi" }]}
        submitLabel={decision?.value === "Reddedildi" ? "Reddet" : "Onayla"}
        danger={decision?.value === "Reddedildi"}
        success="Karar kaydedildi."
        onSubmit={(v) => decision && decideLeave(decision.leave.id, decision.value, v.note)}
      />
      <FormDialog
        open={addingTime}
        onClose={() => setAddingTime(false)}
        title="Çalışma kaydı"
        fields={[
          { name: "employeeId", label: "Çalışan", type: "select", full: true, options: db.employees.map((e) => ({ value: e.id, label: e.name })) },
          { name: "date", label: "Tarih", type: "date", required: true, full: true },
          { name: "hours", label: "Çalışma saati", type: "number", min: 0, required: true },
          { name: "overtime", label: "Fazla mesai", type: "number", min: 0, required: true },
        ]}
        initial={{ date: today(), hours: "8", overtime: "0" }}
        success="Çalışma kaydı eklendi."
        onSubmit={(v) => addTimeEntry(v.employeeId, v.date, Number(v.hours), Number(v.overtime))}
      />
    </>
  );
}
