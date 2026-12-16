import { Fragment, useEffect, useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { AlertTriangle, Loader2, Sparkles, TrendingDown, Wallet } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { Badge, ErrorNote, attempt } from "@/components/ui/kit";
import { apiCapabilities, keyOf } from "@/data/live";
import { api, ApiError } from "@/lib/api";
import { date, money, qty } from "@/lib/format";
import { LIVE } from "@/lib/mode";

/* B16/B17 (live mode only): deterministic forecasts and anomaly rules from the ERP API, plus AI explanations of them. */

type Tone = "ok" | "warn" | "bad" | "info" | "neutral";

/**
 * Loads a read endpoint when /me holds one of the capabilities (no needless 403 calls). The server still
 * decides: a 403 also hides the panel.
 */
function useRead<T>(path: string, anyOf: string[]) {
  const allowed = LIVE && anyOf.some((c) => apiCapabilities().has(c));
  const [state, setState] = useState<{ data?: T; error?: Error; forbidden?: boolean }>(allowed ? {} : { forbidden: true });
  useEffect(() => {
    if (!allowed) return;
    let alive = true;
    api.get<T>(path).then(
      (data) => alive && setState({ data }),
      (error: Error) => alive && setState({ error, forbidden: error instanceof ApiError && error.status === 403 }),
    );
    return () => {
      alive = false;
    };
  }, [path, allowed]);
  return state;
}

const STOCK_READERS = ["inventory.read"];
const CASH_READERS = ["finance.detail", "finance.summary"];
const ANOMALY_READERS = ["commerce.purchase", "commerce.purchase-draft", "commerce.approve", "commerce.summary", "finance.detail", "finance.summary",
  "production.manage", "production.detail", "production.summary"];

/* ------------------------------------------------------------------ AI explanation */

interface NarrativeFact { label: string; title: string }
interface Narrative { topic: string; text: string; grounded: boolean; facts: NarrativeFact[]; modelId: string; generatedAtUtc: string }

function NarrativeText({ text, facts }: { text: string; facts: NarrativeFact[] }) {
  const known = new Map(facts.map((f) => [f.label.toUpperCase(), f]));
  const parts: ReactNode[] = [];
  let last = 0;
  for (const match of text.matchAll(/\[([^[\]]{1,60})\]/g)) {
    const labels = [...match[1].matchAll(/\b(F\d{1,2})\b/gi)].map((m) => m[1].toUpperCase());
    if (!labels.length) continue;
    parts.push(text.slice(last, match.index));
    parts.push(
      <span key={match.index} className="whitespace-nowrap">
        {labels.map((label) => (
          <span key={label} title={known.get(label)?.title ?? "Unverified source"}
            className={known.has(label) ? "mx-0.5 rounded bg-info-soft px-1 text-[11px] font-medium text-info" : "mx-0.5 rounded bg-muted px-1 text-[11px] text-muted-foreground"}>
            {label}{known.has(label) ? "" : "?"}
          </span>
        ))}
      </span>,
    );
    last = (match.index ?? 0) + match[0].length;
  }
  parts.push(text.slice(last));
  return <p className="whitespace-pre-wrap text-[13px] leading-relaxed">{parts.map((p, i) => <Fragment key={i}>{p}</Fragment>)}</p>;
}

/** Button that asks the AI to explain permitted ERP facts; figures always come from the ERP calculations. */
export function NarrativePanel({ topic, orderId, label = "Explain with AI" }: { topic: string; orderId?: string | null; label?: string }) {
  const [state, setState] = useState<{ busy: boolean; result?: Narrative; error?: Error }>({ busy: false });
  if (!LIVE) return null;
  const run = async () => {
    setState({ busy: true });
    try {
      const result = await api.post<Narrative>("/v1/insights/narratives", { topic, orderId: orderId ?? null, language: navigator.language });
      setState({ busy: false, result });
    } catch (error) {
      setState({ busy: false, error: error as Error });
    }
  };
  return (
    <div className="space-y-2">
      <Button size="sm" variant="ghost" disabled={state.busy} onClick={() => void run()}>
        {state.busy ? <Loader2 className="animate-spin" /> : <Sparkles />}{label}
      </Button>
      {state.error && <ErrorNote>{state.error.message}</ErrorNote>}
      {state.result && (
        <div className="space-y-2 rounded-md border-l-2 border-info bg-info-soft/40 px-3 py-2">
          <div className="flex flex-wrap items-center gap-2">
            {state.result.grounded ? <Badge tone="ok">Grounded in ERP data</Badge> : <Badge tone="warn">No source cited</Badge>}
            <span className="text-[11.5px] text-muted-foreground">{state.result.modelId}</span>
          </div>
          <NarrativeText text={state.result.text} facts={state.result.facts} />
          <p className="text-[11.5px] text-muted-foreground">
            Sources: {state.result.facts.map((f) => `[${f.label}] ${f.title}`).join(" · ")}. AI explains these figures; it does not calculate or change records.
          </p>
        </div>
      )}
    </div>
  );
}

/* ------------------------------------------------------------------ B16 stock forecast */

interface ForecastRow {
  productId: string; productCode: string; productName: string; warehouseId: string; warehouseCode: string;
  onHand: number; reorderLevel: number; averageDailyUse: number; daysOfCover: number | null; projectedStockout: string | null;
  status: "Out" | "Critical" | "Watch" | "OK"; suggestedQuantity: number; supplierId: string | null; supplierCode: string | null; lastUnitPrice: number | null;
}
interface Forecast { asOfUtc: string; windowDays: number; coverTargetDays: number; method: string; rows: ForecastRow[] }
const STATUS_TONE: Record<ForecastRow["status"], Tone> = { Out: "bad", Critical: "bad", Watch: "warn", OK: "ok" };

export function StockForecastCard() {
  const forecast = useRead<Forecast>("/v1/insights/stock-forecast?windowDays=30", STOCK_READERS);
  const [all, setAll] = useState(false);
  if (!LIVE || forecast.forbidden) return null;
  const caps = apiCapabilities();
  const canPropose = caps.has("commerce.purchase-draft") || caps.has("commerce.purchase");
  const rows = forecast.data?.rows.filter((r) => all || r.status !== "OK") ?? [];
  const propose = (r: ForecastRow) =>
    attempt(
      () => api.post("/v1/ai/proposals/purchase-draft", {
        requestId: crypto.randomUUID(),
        data: { partnerId: r.supplierId, lines: [{ productId: r.productId, quantity: r.suggestedQuantity, unitPrice: r.lastUnitPrice, demoTaxRate: 0.2 }] },
      }),
      "Purchase draft proposal created. Confirm or reject it on the AI Assistant page.",
    );

  return (
    <Card>
      <CardHeader
        title={<span className="flex items-center gap-1.5"><TrendingDown className="size-4" aria-hidden />Stock-out forecast</span>}
        description={forecast.data ? `Based on the last ${forecast.data.windowDays} days of outbound movements; target cover ${forecast.data.coverTargetDays} days.` : undefined}
        action={<Button size="sm" variant="ghost" onClick={() => setAll((v) => !v)}>{all ? "Needs attention only" : "Show all"}</Button>}
      />
      <div className="space-y-3 p-4">
        {forecast.error && <ErrorNote>{forecast.error.message}</ErrorNote>}
        {forecast.data && rows.length === 0 && <p className="text-[13px] text-muted-foreground">No item needs attention.</p>}
        {rows.length > 0 && (
          <div className="overflow-x-auto">
            <table className="w-full text-[12.5px]">
              <thead className="text-left text-[11.5px] text-muted-foreground">
                <tr><th className="py-1 pr-2">Product</th><th className="pr-2 text-right">On hand</th><th className="pr-2 text-right">Daily use</th><th className="pr-2 text-right">Cover</th><th className="pr-2">Stock-out</th><th className="pr-2">Status</th><th className="pr-2">Suggestion</th><th /></tr>
              </thead>
              <tbody>
                {rows.map((r) => (
                  <tr key={r.productId + r.warehouseId} className="border-t">
                    <td className="py-1.5 pr-2"><span className="font-medium">{r.productCode}</span> <span className="text-muted-foreground">{r.warehouseCode}</span></td>
                    <td className="pr-2 text-right font-mono">{qty(r.onHand)}</td>
                    <td className="pr-2 text-right font-mono">{qty(r.averageDailyUse)}</td>
                    <td className="pr-2 text-right font-mono">{r.daysOfCover === null ? "—" : `${r.daysOfCover} d`}</td>
                    <td className="pr-2">{r.projectedStockout ? date(r.projectedStockout) : "—"}</td>
                    <td className="pr-2"><Badge tone={STATUS_TONE[r.status]}>{r.status}</Badge></td>
                    <td className="pr-2">
                      {r.suggestedQuantity > 0
                        ? r.supplierCode ? `${qty(r.suggestedQuantity)} from ${r.supplierCode} at ${money(r.lastUnitPrice ?? 0)}` : `Plan production of ${qty(r.suggestedQuantity)}`
                        : "—"}
                    </td>
                    <td className="text-right">
                      {canPropose && r.suggestedQuantity > 0 && r.supplierId && r.lastUnitPrice !== null && (
                        <Button size="sm" variant="ghost" onClick={() => propose(r)}>Propose purchase</Button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        {forecast.data && <p className="text-[11.5px] text-muted-foreground">{forecast.data.method}</p>}
        <NarrativePanel topic="stock-forecast" />
      </div>
    </Card>
  );
}

/* ------------------------------------------------------------------ B16 cash flow */

interface Bucket { days: number; receivables: number; payables: number; net: number; projectedBalance: number; receivableCount: number; payableCount: number }
interface CashFlow { asOfUtc: string; openingCash: number; overdueReceivables: number; overduePayables: number; laterReceivables: number; laterPayables: number; method: string; buckets: Bucket[] }

export function CashFlowCard() {
  const cash = useRead<CashFlow>("/v1/insights/cash-flow", CASH_READERS);
  if (!LIVE || cash.forbidden) return null;
  return (
    <Card>
      <CardHeader title={<span className="flex items-center gap-1.5"><Wallet className="size-4" aria-hidden />Cash flow forecast</span>}
        description={cash.data ? `Opening cash ${money(cash.data.openingCash)}` : undefined} />
      <div className="space-y-3 p-4">
        {cash.error && <ErrorNote>{cash.error.message}</ErrorNote>}
        {cash.data && (
          <>
            <table className="w-full text-[12.5px]">
              <thead className="text-left text-[11.5px] text-muted-foreground">
                <tr><th className="py-1">Window</th><th className="text-right">In</th><th className="text-right">Out</th><th className="text-right">Net</th><th className="text-right">Projected balance</th></tr>
              </thead>
              <tbody>
                {cash.data.buckets.map((b) => (
                  <tr key={b.days} className="border-t">
                    <td className="py-1.5">≤ {b.days} days</td>
                    <td className="text-right font-mono">{money(b.receivables)}</td>
                    <td className="text-right font-mono">{money(b.payables)}</td>
                    <td className={`text-right font-mono ${b.net < 0 ? "text-bad" : ""}`}>{money(b.net)}</td>
                    <td className={`text-right font-mono ${b.projectedBalance < 0 ? "text-bad" : ""}`}>{money(b.projectedBalance)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            {(cash.data.overdueReceivables > 0 || cash.data.overduePayables > 0) && (
              <p className="text-[12px] text-warn">Overdue: {money(cash.data.overdueReceivables)} receivable, {money(cash.data.overduePayables)} payable (counted in the first window).</p>
            )}
            <p className="text-[11.5px] text-muted-foreground">{cash.data.method}</p>
          </>
        )}
        <NarrativePanel topic="cash-flow" />
      </div>
    </Card>
  );
}

/* ------------------------------------------------------------------ B17 anomalies */

interface Anomaly { kind: string; severity: "High" | "Medium"; title: string; detail: string; sourceType: string; sourceId: string; rule: string; occurredAtUtc: string }

function sourceLink(a: Anomaly) {
  const key = keyOf(a.sourceId);
  if (a.sourceType === "PurchaseOrder") return `/purchasing/${encodeURIComponent(key)}`;
  if (a.sourceType === "Invoice") return `/invoices/${encodeURIComponent(key)}`;
  if (a.sourceType === "ProductionOrder") return `/production/${encodeURIComponent(key)}`;
  return null;
}

export function AnomalyCard() {
  const anomalies = useRead<Anomaly[]>("/v1/insights/anomalies", ANOMALY_READERS);
  if (!LIVE || anomalies.forbidden) return null;
  return (
    <Card>
      <CardHeader title={<span className="flex items-center gap-1.5"><AlertTriangle className="size-4" aria-hidden />Anomaly alerts</span>}
        description="Rule-based checks on records you may see. A flag is a prompt to check, not a finding of fault." />
      <div className="space-y-3 p-4">
        {anomalies.error && <ErrorNote>{anomalies.error.message}</ErrorNote>}
        {anomalies.data?.length === 0 && <p className="text-[13px] text-muted-foreground">No anomaly found.</p>}
        <ul className="space-y-2">
          {anomalies.data?.map((a) => {
            const to = sourceLink(a);
            return (
              <li key={a.kind + a.sourceId} className="rounded-md border px-2.5 py-2 text-[12.5px]">
                <div className="flex items-start justify-between gap-2">
                  <p className="font-medium">{to ? <Link to={to} className="hover:underline">{a.title}</Link> : a.title}</p>
                  <Badge tone={a.severity === "High" ? "bad" : "warn"}>{a.severity}</Badge>
                </div>
                <p>{a.detail}</p>
                <p className="text-[11.5px] text-muted-foreground">Rule: {a.rule}</p>
              </li>
            );
          })}
        </ul>
        {anomalies.data && anomalies.data.length > 0 && <NarrativePanel topic="anomalies" />}
      </div>
    </Card>
  );
}

/* ------------------------------------------------------------------ B17 dashboard narrator */

export function BriefingCard() {
  if (!LIVE) return null;
  return (
    <Card>
      <CardHeader title={<span className="flex items-center gap-1.5"><Sparkles className="size-4" aria-hidden />AI briefing</span>}
        description="A short summary of your dashboard, forecasts and alerts, limited to what your role may see." />
      <div className="p-4"><NarrativePanel topic="dashboard" label="Summarise my day" /></div>
    </Card>
  );
}
