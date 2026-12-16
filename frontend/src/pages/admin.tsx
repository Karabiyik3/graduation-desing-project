import { useEffect, useMemo, useState } from "react";
import { Card } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { Button } from "@/components/ui/button";
import { FormDialog } from "@/components/ui/dialogs";
import { Select } from "@/components/ui/input";
import { Badge, PageHeader, StatusBadge, Tabs, attempt, useTab } from "@/components/ui/kit";
import { api } from "@/lib/api";
import { useIntegrations } from "@/lib/integrations";
import { LIVE } from "@/lib/mode";
import { PERMISSION_LABELS, ROLE_LABELS, can, type Permission } from "@/data/permissions";
import { Check } from "lucide-react";
import { updateUser, useDb } from "@/data/store";
import type { AppUser, AuditEvent, Role } from "@/data/types";
import { dateTime } from "@/lib/format";

const roleOptions = (Object.keys(ROLE_LABELS) as Role[]).map((value) => ({ value, label: ROLE_LABELS[value] }));

export function UsersPage() {
  const db = useDb();
  const [editing, setEditing] = useState<AppUser | null>(null);
  const columns: Column<AppUser>[] = [
    { header: "Name", cell: (u) => <span className="font-medium">{u.name}</span>, sort: (u) => u.name },
    { header: "Email", cell: (u) => u.email || "—", optional: true },
    { header: "Role", cell: (u) => (u.role ? ROLE_LABELS[u.role] : "—"), sort: (u) => (u.role ? ROLE_LABELS[u.role] : "") },
    { header: "Status", cell: (u) => <StatusBadge status={u.active ? "Active" : "Inactive"} /> },
    {
      header: "Actions",
      align: "right",
      cell: (u) => (
        <div className="flex justify-end gap-1">
          <Button size="sm" variant="ghost" onClick={() => setEditing(u)}>Change role</Button>
          <Button size="sm" variant="ghost" onClick={() => attempt(() => updateUser(u.id, { active: !u.active }), u.active ? "User deactivated." : "User activated.")}>
            {u.active ? "Deactivate" : "Activate"}
          </Button>
        </div>
      ),
    },
  ];
  return (
    <>
      <PageHeader title="Users" description="Users are never deleted; they are deactivated so historical records stay intact." />
      <Card>
        <DataTable caption="Users" columns={columns} rows={db.users} rowKey={(u) => u.id} search={(u) => `${u.name} ${u.email}`} searchPlaceholder="Search name or email" />
      </Card>
      <FormDialog
        open={!!editing}
        onClose={() => setEditing(null)}
        title={`Change role · ${editing?.name ?? ""}`}
        fields={[{ name: "role", label: "Role", type: "select", options: roleOptions, full: true }]}
        initial={{ role: editing?.role ?? "employee" }}
        success="Role updated."
        onSubmit={(v) => editing && updateUser(editing.id, { role: v.role as Role })}
      />
    </>
  );
}

interface OutboxRow { id: string; channel: string; topic: string; subject: string; recipient: string; status: string; attempts: number; lastError: string | null; createdAt: string; sentAt: string | null }

const REASONS: Record<string, string> = {
  smtp_not_configured: "E-mail is not configured",
  no_recipient_address: "No e-mail address for the recipient",
  webhook_not_configured: "Chat webhook is not configured",
  google_not_configured: "Google is not configured",
};

/** Messages the system queued after business events: e-mail, chat webhook, Google Calendar. */
function MessagesPanel() {
  const integrations = useIntegrations();
  const [rows, setRows] = useState<OutboxRow[]>([]);
  useEffect(() => {
    api.get<{ items: OutboxRow[] }>("/v1/integrations/messages?pageSize=100").then((p) => setRows(p.items), () => setRows([]));
  }, []);
  const columns: Column<OutboxRow>[] = [
    { header: "Queued", cell: (m) => dateTime(m.createdAt), mono: true, sort: (m) => m.createdAt },
    { header: "Channel", cell: (m) => m.channel, sort: (m) => m.channel },
    { header: "Event", cell: (m) => m.topic, sort: (m) => m.topic },
    { header: "Subject", cell: (m) => <span className="font-medium">{m.subject}</span>, optional: true },
    { header: "To", cell: (m) => m.recipient, optional: true },
    { header: "Result", cell: (m) => <div title={m.lastError ?? undefined}><StatusBadge status={m.status === "Sent" ? "Success" : m.status === "Failed" ? "Rejected" : m.status} /></div>, text: (m) => m.status },
    { header: "Detail", cell: (m) => (m.lastError ? REASONS[m.lastError] ?? m.lastError : m.sentAt ? `Sent ${dateTime(m.sentAt)}` : "—"), optional: true },
  ];
  return (
    <>
      <div className="mb-3 flex flex-wrap gap-2 text-xs">
        {[["E-mail", integrations?.email], ["Google", integrations?.google], ["Chat webhook", integrations?.chatWebhook], ["Weekly digest", integrations?.weeklyDigest], ["Exchange rates", integrations?.exchangeRates]].map(([label, on]) => (
          <Badge key={String(label)} tone={on ? "ok" : "neutral"}>{String(label)}: {on ? "on" : "off"}</Badge>
        ))}
      </div>
      <Card>
        <DataTable caption="Outgoing messages" columns={columns} rows={rows} rowKey={(m) => m.id} pageSize={15} search={(m) => `${m.topic} ${m.subject}`} searchPlaceholder="Search event or subject" emptyTitle="No messages yet" />
      </Card>
    </>
  );
}

export function AuditPage() {
  const [tab, setTab] = useTab("audit");
  const db = useDb();
  const [outcome, setOutcome] = useState("");
  const rows = useMemo(
    () => [...db.audit].sort((a, b) => b.at.localeCompare(a.at)).filter((e) => !outcome || e.outcome === outcome),
    [db.audit, outcome],
  );
  const columns: Column<AuditEvent>[] = [
    { header: "Time", cell: (e) => dateTime(e.at), mono: true, sort: (e) => e.at },
    { header: "User", cell: (e) => e.actor, sort: (e) => e.actor },
    { header: "Action", cell: (e) => e.action },
    { header: "Record", cell: (e) => e.reference, mono: true },
    { header: "Outcome", cell: (e) => <div title={e.detail}><StatusBadge status={e.outcome} /></div> },
    { header: "Detail", cell: (e) => e.detail || "—", optional: true },
    { header: "Correlation ID", cell: (e) => e.correlationId.slice(0, 8), mono: true, optional: true },
  ];
  return (
    <>
      <PageHeader title="Audit log" description="Successful and rejected actions, listed read-only." />
      {LIVE && <Tabs value={tab} onChange={setTab} tabs={[{ id: "audit", label: "Audit log" }, { id: "messages", label: "Outgoing messages" }]} />}
      {LIVE && tab === "messages" ? <MessagesPanel /> : <Card>
        <DataTable
          caption="Audit log"
          columns={columns}
          rows={rows}
          rowKey={(e) => e.id}
          pageSize={15}
          search={(e) => `${e.actor} ${e.action} ${e.reference}`}
          searchPlaceholder="Search user, action or record"
          toolbar={
            <Select aria-label="Outcome" className="w-40" value={outcome} onChange={(e) => setOutcome(e.target.value)}>
              <option value="">All outcomes</option>
              <option value="Success">Success</option>
              <option value="Rejected">Rejected</option>
            </Select>
          }
        />
      </Card>}
    </>
  );
}

/** Read-only matrix of the role permissions the screens use. The backend enforces the same scopes. */
export function PermissionsPage() {
  const roles = Object.keys(ROLE_LABELS) as Role[];
  const permissions = Object.keys(PERMISSION_LABELS) as Permission[];
  return (
    <>
      <PageHeader title="Role permissions" description="Which role can do what. Roles are changed on the Users screen; the permissions of a role are fixed." />
      <Card>
        <div className="overflow-x-auto">
          <table className="w-full border-collapse text-[13px]">
            <caption className="sr-only">Role permissions</caption>
            <thead>
              <tr className="border-b text-xs text-muted-foreground">
                <th scope="col" className="px-3 py-2 text-left font-medium">Permission</th>
                {roles.map((r) => <th key={r} scope="col" className="px-2 py-2 text-center font-medium whitespace-nowrap">{ROLE_LABELS[r]}</th>)}
              </tr>
            </thead>
            <tbody>
              {permissions.map((p) => (
                <tr key={p} className="border-b last:border-b-0">
                  <th scope="row" className="px-3 py-1.5 text-left font-normal"><span className="font-medium">{PERMISSION_LABELS[p]}</span><span className="num ml-2 text-[11px] text-muted-foreground">{p}</span></th>
                  {roles.map((r) => (
                    <td key={r} className="px-2 py-1.5 text-center">
                      {can(r, p) ? <Check className="mx-auto size-4 text-ok" aria-label="Allowed" /> : <span className="text-muted-foreground" aria-label="Not allowed">·</span>}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>
    </>
  );
}
