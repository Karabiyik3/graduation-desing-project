import { useMemo, useState } from "react";
import { Card } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { Button } from "@/components/ui/button";
import { FormDialog } from "@/components/ui/dialogs";
import { Select } from "@/components/ui/input";
import { PageHeader, StatusBadge, attempt } from "@/components/ui/kit";
import { ROLE_LABELS } from "@/data/permissions";
import { updateUser, useDb } from "@/data/store";
import type { AppUser, AuditEvent, Role } from "@/data/types";
import { dateTime } from "@/lib/format";

const roleOptions = (Object.keys(ROLE_LABELS) as Role[]).map((value) => ({ value, label: ROLE_LABELS[value] }));

export function UsersPage() {
  const db = useDb();
  const [editing, setEditing] = useState<AppUser | null>(null);
  const columns: Column<AppUser>[] = [
    { header: "Ad", cell: (u) => <span className="font-medium">{u.name}</span>, sort: (u) => u.name },
    { header: "E-posta", cell: (u) => u.email, optional: true },
    { header: "Rol", cell: (u) => ROLE_LABELS[u.role], sort: (u) => ROLE_LABELS[u.role] },
    { header: "Durum", cell: (u) => <StatusBadge status={u.active ? "Aktif" : "Pasif"} /> },
    {
      header: "İşlem",
      align: "right",
      cell: (u) => (
        <div className="flex justify-end gap-1">
          <Button size="sm" variant="ghost" onClick={() => setEditing(u)}>Rol değiştir</Button>
          <Button size="sm" variant="ghost" onClick={() => attempt(() => updateUser(u.id, { active: !u.active }), u.active ? "Kullanıcı pasifleştirildi." : "Kullanıcı etkinleştirildi.")}>
            {u.active ? "Pasifleştir" : "Etkinleştir"}
          </Button>
        </div>
      ),
    },
  ];
  return (
    <>
      <PageHeader title="Kullanıcılar" description="Kullanıcılar silinmez, geçmiş kayıtlar korunsun diye pasifleştirilir." />
      <Card>
        <DataTable caption="Kullanıcılar" columns={columns} rows={db.users} rowKey={(u) => u.id} search={(u) => `${u.name} ${u.email}`} searchPlaceholder="Ad veya e-posta ara" />
      </Card>
      <FormDialog
        open={!!editing}
        onClose={() => setEditing(null)}
        title={`Rol değiştir · ${editing?.name ?? ""}`}
        fields={[{ name: "role", label: "Rol", type: "select", options: roleOptions, full: true }]}
        initial={{ role: editing?.role ?? "employee" }}
        success="Rol güncellendi."
        onSubmit={(v) => editing && updateUser(editing.id, { role: v.role as Role })}
      />
    </>
  );
}

export function AuditPage() {
  const db = useDb();
  const [outcome, setOutcome] = useState("");
  const rows = useMemo(
    () => [...db.audit].sort((a, b) => b.at.localeCompare(a.at)).filter((e) => !outcome || e.outcome === outcome),
    [db.audit, outcome],
  );
  const columns: Column<AuditEvent>[] = [
    { header: "Zaman", cell: (e) => dateTime(e.at), mono: true, sort: (e) => e.at },
    { header: "Kullanıcı", cell: (e) => e.actor, sort: (e) => e.actor },
    { header: "İşlem", cell: (e) => e.action },
    { header: "Kayıt", cell: (e) => e.reference, mono: true },
    { header: "Sonuç", cell: (e) => <div title={e.detail}><StatusBadge status={e.outcome} /></div> },
    { header: "Açıklama", cell: (e) => e.detail || "—", optional: true },
    { header: "Correlation ID", cell: (e) => e.correlationId.slice(0, 8), mono: true, optional: true },
  ];
  return (
    <>
      <PageHeader title="İşlem Geçmişi" description="Başarılı ve reddedilen işlemler salt okunur listelenir." />
      <Card>
        <DataTable
          caption="İşlem geçmişi"
          columns={columns}
          rows={rows}
          rowKey={(e) => e.id}
          pageSize={15}
          search={(e) => `${e.actor} ${e.action} ${e.reference}`}
          searchPlaceholder="Kullanıcı, işlem veya kayıt ara"
          toolbar={
            <Select aria-label="Sonuç" className="w-40" value={outcome} onChange={(e) => setOutcome(e.target.value)}>
              <option value="">Tüm sonuçlar</option>
              <option value="Başarılı">Başarılı</option>
              <option value="Reddedildi">Reddedildi</option>
            </Select>
          }
        />
      </Card>
    </>
  );
}
