import { useCallback, useEffect, useState } from "react";
import { Bot, Check, FileText, RefreshCw, SendHorizontal, ShieldCheck, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Badge, EmptyState, ErrorNote, PageHeader, StatusBadge, attempt } from "@/components/ui/kit";
import { keyOf, refreshLive } from "@/data/live";
import { partnerName, productName } from "@/data/selectors";
import { useDb } from "@/data/store";
import { api } from "@/lib/api";
import { date, dateTime, money, qty } from "@/lib/format";
import { LIVE } from "@/lib/mode";

const READ_TOOLS = ["Stock levels", "Material requirements", "Permitted finance summary", "Your own leave information", "Energy indicators"];
const WRITE_ACTIONS = ["Create a purchase draft", "Request your own leave"];

interface Proposal {
  id: string;
  action: "CreatePurchaseDraft" | "RequestOwnLeave";
  status: "Pending" | "Executed" | "Rejected";
  payload: string;
  expiresAt: string;
  version: number;
  resultId: string | null;
  createdAt: string;
}

interface PurchasePayload { number: string; partnerId: string; lines: { productId: string; quantity: number; unitPrice: number; demoTaxRate: number }[] }
interface LeavePayload { startDate: string; endDate: string; category: string }

/** Owner-only review of AI proposals. Nothing is recorded until the signed-in user confirms here. */
function ProposalPanel() {
  const db = useDb();
  const [items, setItems] = useState<Proposal[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [now, setNow] = useState(() => Date.now());

  const load = useCallback(async () => {
    try {
      const page = await api.get<{ items: Proposal[] }>("/v1/ai/proposals?pageSize=50");
      setItems(page.items);
      setNow(Date.now());
      setError(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Proposals could not be loaded.");
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const decide = (p: Proposal, verb: "confirm" | "reject") =>
    attempt(
      () =>
        api
          .post(`/v1/ai/proposals/${p.id}/${verb}`, { expectedVersion: p.version })
          .then(() => Promise.all([load(), verb === "confirm" ? refreshLive() : undefined])),
      verb === "confirm" ? (p.action === "CreatePurchaseDraft" ? "Purchase draft created." : "Leave request created.") : "Proposal rejected.",
    );

  function describe(p: Proposal) {
    if (p.action === "CreatePurchaseDraft") {
      const body = JSON.parse(p.payload) as PurchasePayload;
      const net = body.lines.reduce((s, l) => s + l.quantity * l.unitPrice, 0);
      return {
        title: `Purchase draft · ${partnerName(db, keyOf(body.partnerId))}`,
        detail: `${body.lines.map((l) => `${productName(db, keyOf(l.productId))} × ${qty(l.quantity)}`).join(", ")} · ${money(net)} excl. VAT`,
      };
    }
    const body = JSON.parse(p.payload) as LeavePayload;
    return { title: `${body.category} leave`, detail: `${date(body.startDate)} – ${date(body.endDate)}` };
  }

  return (
    <Card>
      <CardHeader
        title="AI proposals"
        description="Proposals expire after 15 minutes. Confirming runs the normal ERP rules with your current permissions; purchase drafts still need approval."
        action={<Button variant="ghost" size="icon" aria-label="Refresh proposals" onClick={() => void load()}><RefreshCw /></Button>}
      />
      {error && <div className="p-4"><ErrorNote>{error}</ErrorNote></div>}
      {items.length === 0 ? (
        <EmptyState title="No proposals yet" />
      ) : (
        <ul>
          {items.map((p) => {
            const { title, detail } = describe(p);
            const expired = p.status === "Pending" && new Date(p.expiresAt).getTime() <= now;
            return (
              <li key={p.id} className="flex flex-wrap items-center gap-3 border-b px-4 py-3 text-[13px] last:border-b-0">
                <div className="min-w-0 flex-1">
                  <p className="font-medium">{title}</p>
                  <p className="truncate text-xs text-muted-foreground">{detail}</p>
                  <p className="text-xs text-muted-foreground">Proposed {dateTime(p.createdAt)}{p.status === "Pending" && !expired && ` · expires ${dateTime(p.expiresAt)}`}</p>
                </div>
                {expired ? <Badge tone="neutral">Expired</Badge> : <StatusBadge status={p.status === "Executed" ? "Completed" : p.status} />}
                {p.status === "Pending" && (
                  <div className="flex gap-1">
                    <Button size="sm" variant="ghost" onClick={() => decide(p, "reject")}><X />Reject</Button>
                    {!expired && <Button size="sm" onClick={() => decide(p, "confirm")}><Check />Confirm</Button>}
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </Card>
  );
}

/** Chat stays disabled until a model provider is connected; no fake AI output is shown. */
export function AssistantPage() {
  return (
    <>
      <PageHeader title="AI Assistant" description="Reserved for answers grounded in documents and the ERP data you are authorised to see." actions={<Badge tone="warn">Chat not connected</Badge>} />
      <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_300px]">
        <div className="space-y-4">
          <Card className="flex min-h-[260px] flex-col">
            <div className="flex flex-1 flex-col items-center justify-center p-6 text-center">
              <Bot className="mb-3 size-6 text-muted-foreground" aria-hidden />
              <p className="text-sm font-medium">Chat is not available yet</p>
              <p className="mt-1 max-w-sm text-[13px] text-muted-foreground">
                Your questions will be answered here once a model provider is connected. Until then, no sample answers are generated.
              </p>
            </div>
            <form className="flex gap-2 border-t p-3" onSubmit={(e) => e.preventDefault()}>
              <Input aria-label="Question" disabled placeholder="Enabled once the service is connected" />
              <Button type="submit" size="icon" disabled aria-label="Send"><SendHorizontal /></Button>
            </form>
          </Card>
          {LIVE && <ProposalPanel />}
        </div>
        <div className="space-y-4">
          <Card>
            <CardHeader title={<span className="flex items-center gap-1.5"><FileText className="size-4" aria-hidden />Data it can read</span>} description="Your current permissions are checked on every call." />
            <ul className="space-y-1.5 p-4 text-[13px]">{READ_TOOLS.map((item) => <li key={item}>{item}</li>)}</ul>
          </Card>
          <Card>
            <CardHeader title={<span className="flex items-center gap-1.5"><ShieldCheck className="size-4" aria-hidden />Actions it can propose</span>} description="Nothing is recorded without your confirmation." />
            <ul className="space-y-1.5 p-4 text-[13px]">{WRITE_ACTIONS.map((item) => <li key={item}>{item}</li>)}</ul>
          </Card>
        </div>
      </div>
    </>
  );
}
