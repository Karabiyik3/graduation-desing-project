import { Fragment, useCallback, useEffect, useRef, useState, type FormEvent, type KeyboardEvent, type ReactNode } from "react";
import { Bot, Check, Cpu, Database, FileText, Loader2, RefreshCw, RotateCcw, SendHorizontal, ShieldCheck, Upload, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Badge, EmptyState, ErrorNote, PageHeader, StatusBadge, attempt } from "@/components/ui/kit";
import { apiCapabilities, keyOf, refreshLive } from "@/data/live";
import { DocumentProposalCard, openAttachment, useProposalAttachments } from "@/components/documents";
import { partnerName, productName } from "@/data/selectors";
import { useDb } from "@/data/store";
import { useAuth } from "@/hooks/use-auth";
import { api, ApiError } from "@/lib/api";
import { date, dateTime, money, qty } from "@/lib/format";
import { LIVE } from "@/lib/mode";
import { getSupabase } from "@/lib/supabase";
import type { AssistantPage } from "@/lib/assistant-page";
import { Link } from "react-router-dom";
import type { ProblemDetails } from "@/types";

const READ_TOOLS = ["Company documents you may access", "Stock levels and stock-out forecast", "Material requirements", "Permitted finance summary and cash flow forecast",
  "Your own leave information", "Energy indicators", "Anomaly alerts", "Audit trail (audit permission)"];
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
function ProposalPanel({ reloadKey }: { reloadKey: number }) {
  const db = useDb();
  const sources = useProposalAttachments(reloadKey);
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
  }, [load, reloadKey]);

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
                  {sources.get(p.id) && (
                    <button type="button" className="mt-0.5 inline-flex items-center gap-1 text-xs text-info hover:underline" onClick={() => void openAttachment(sources.get(p.id)!)}>
                      <FileText className="size-3" aria-hidden />Source document: {sources.get(p.id)!.fileName}
                    </button>
                  )}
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

/* ------------------------------------------------------------------ S09 live chat (Cem) */

interface Citation { sourceReferenceId: string; label: string; kind: "document" | "erp"; title: string; detail: string; excerpt: string | null; queriedAtUtc: string | null }
interface ToolTrace { tool: string; label: string | null; succeeded: boolean; code: string | null }
interface Answer { sessionId: string; messageId: string; answer: string; grounded: boolean; citations: Citation[]; tools: ToolTrace[]; modelId: string; answeredAtUtc: string }
interface Source { documentTitle: string; version: string; versionStatus: string; isCurrentVersion: boolean; location: string; content: string }
interface ModelOption { id: string; label: string; ready: boolean }
interface ModelStatus { provider: string; generationModel: string; embeddingModel: string; ready: boolean; detail: string; models?: ModelOption[] }

const MODEL_KEY = "erp.assistant.model";
/** Gemini by default; the user's last pick is remembered in this browser. */
function useModelChoice(models: ModelOption[] | undefined) {
  const [picked, setPicked] = useState(() => localStorage.getItem(MODEL_KEY) ?? "gemini");
  const available = (models ?? []).filter((m) => m.ready);
  const current = available.some((m) => m.id === picked) ? picked : (available.find((m) => m.id === "gemini") ?? available[0])?.id ?? "gemini";
  const choose = (id: string) => {
    localStorage.setItem(MODEL_KEY, id);
    setPicked(id);
  };
  return { current, choose, options: models ?? [] };
}
interface DocVersion { versionId: string; version: string; status: string; fileName: string; failureCode: string | null; needsReindex: boolean; passageCount: number; roles: string[]; indexingQueued: boolean }
interface Doc { documentId: string; title: string; versions: DocVersion[] }
type Turn = { id: number; question: string; answer?: Answer; error?: Error };

const ERP_ROLES = ["Administrator", "Manager", "Sales Officer", "Purchasing Officer", "Warehouse Officer", "Accountant", "Production Planner", "HR Officer", "Employee"];
const TOOL_NAMES: Record<string, string> = {
  read_current_page: "Current ERP page",
  search_documents: "Document search",
  get_stock: "Stock levels",
  get_material_requirements: "Material requirements",
  get_financial_summary: "Finance summary",
  get_my_leave: "My leave balance",
  get_energy_indicators: "Energy indicators",
  get_stock_forecast: "Stock-out forecast",
  get_cash_flow_forecast: "Cash flow forecast",
  get_anomalies: "Anomaly checks",
  get_audit_events: "Audit trail",
  propose_purchase_draft: "Purchase draft proposal",
  propose_own_leave: "Leave request proposal",
};
const PROPOSAL_TOOLS = new Set(["propose_purchase_draft", "propose_own_leave"]);
const VERSION_TONES: Record<string, "ok" | "warn" | "bad" | "info" | "neutral"> = {
  Queued: "warn", Indexing: "warn", Ready: "info", Active: "ok", Superseded: "neutral", Failed: "bad", Deactivated: "neutral",
};

function Problem({ error }: { error: Error }) {
  return <ErrorNote>{error instanceof ApiError ? `ERP (${error.status}) · ` : ""}{error.message}</ErrorNote>;
}

/** Turns [P1] / [T2] markers into clickable labels; anything else in brackets stays plain text. */
function AnswerText({ text, citations, onOpen }: { text: string; citations: Citation[]; onOpen: (c: Citation) => void }) {
  const known = new Map(citations.map((c) => [c.label.toUpperCase(), c]));
  const parts: ReactNode[] = [];
  let last = 0;
  for (const match of text.matchAll(/\[([^[\]]{1,60})\]/g)) {
    const labels = [...match[1].matchAll(/\b([PT]\d{1,3})\b/gi)].map((m) => m[1].toUpperCase());
    if (!labels.length) continue;
    parts.push(text.slice(last, match.index));
    parts.push(
      <span key={match.index} className="whitespace-nowrap">
        {labels.map((label) => {
          const citation = known.get(label);
          return citation ? (
            <button key={label} type="button" onClick={() => onOpen(citation)} title={citation.title}
              className="mx-0.5 rounded bg-info-soft px-1 text-[11px] font-medium text-info hover:underline">{label}</button>
          ) : (
            <span key={label} className="mx-0.5 rounded bg-muted px-1 text-[11px] text-muted-foreground" title="Unverified source">{label}?</span>
          );
        })}
      </span>,
    );
    last = (match.index ?? 0) + match[0].length;
  }
  parts.push(text.slice(last));
  return <p className="whitespace-pre-wrap text-[13.5px] leading-relaxed">{parts.map((p, i) => <Fragment key={i}>{p}</Fragment>)}</p>;
}

function AnswerCard({ answer }: { answer: Answer }) {
  const [open, setOpen] = useState<{ citation: Citation; source?: Source; error?: Error } | null>(null);
  const show = async (citation: Citation) => {
    setOpen({ citation });
    if (citation.kind !== "document") return;
    try {
      // AI07: the source is re-authorised on every read.
      setOpen({ citation, source: await api.get<Source>(`/v1/assistant/sources/${citation.sourceReferenceId}`) });
    } catch (error) {
      setOpen({ citation, error: error as Error });
    }
  };
  return (
    <div className="space-y-2">
      <div className="flex flex-wrap items-center gap-2">
        {answer.grounded ? <Badge tone="ok">Grounded answer</Badge> : <Badge tone="warn">No source cited</Badge>}
        <span className="text-[11.5px] text-muted-foreground">{answer.modelId}</span>
      </div>
      <AnswerText text={answer.answer} citations={answer.citations} onOpen={(c) => void show(c)} />
      {answer.citations.length > 0 && (
        <div className="space-y-1.5">
          {answer.citations.map((c) => (
            <button key={c.sourceReferenceId} type="button" onClick={() => void show(c)}
              className="flex w-full items-start gap-2 rounded-md border bg-background px-2.5 py-1.5 text-left text-[12.5px] hover:bg-muted">
              {c.kind === "document" ? <FileText className="mt-0.5 size-3.5 shrink-0" aria-hidden /> : <Database className="mt-0.5 size-3.5 shrink-0" aria-hidden />}
              <span className="min-w-0">
                <span className="font-medium">[{c.label}] {c.title}</span>
                <span className="block truncate text-muted-foreground">{c.detail}</span>
              </span>
            </button>
          ))}
        </div>
      )}
      {open && (
        <div className="rounded-md border-l-2 border-info bg-info-soft/40 px-3 py-2 text-[12.5px]">
          {open.citation.kind === "erp" ? (
            <>
              <p className="font-medium">ERP record · {open.citation.title}</p>
              <p className="text-muted-foreground">{open.citation.detail}</p>
              {open.citation.queriedAtUtc && <p className="text-muted-foreground">Queried {dateTime(open.citation.queriedAtUtc)}</p>}
            </>
          ) : open.error ? (
            <Problem error={open.error} />
          ) : open.source ? (
            <>
              <p className="font-medium">
                {open.source.documentTitle} v{open.source.version} · {open.source.location}
                {!open.source.isCurrentVersion && <span className="ml-1 text-warn">(earlier version)</span>}
              </p>
              <p className="mt-1 whitespace-pre-wrap">{open.source.content}</p>
            </>
          ) : (
            <p className="text-muted-foreground">Opening source…</p>
          )}
        </div>
      )}
      {answer.tools.length > 0 && (
        <p className="text-[11.5px] text-muted-foreground">
          Tools used:{" "}
          {answer.tools.map((t, i) => (
            <span key={i} className={t.succeeded ? "" : "text-bad"}>
              {i > 0 && ", "}
              {TOOL_NAMES[t.tool] ?? t.tool}
              {t.label ? ` (${t.label})` : ""}
              {!t.succeeded && t.code ? ` — ${t.code}` : ""}
            </span>
          ))}
        </p>
      )}
    </div>
  );
}

function Chat({ ready, suggestions, onProposal, page, models }: { ready: boolean; suggestions: string[]; onProposal: () => void; page?: AssistantPage; models?: ModelOption[] }) {
  const choice = useModelChoice(models);
  const [turns, setTurns] = useState<Turn[]>([]);
  const [question, setQuestion] = useState("");
  const [busy, setBusy] = useState(false);
  const session = useRef<string | null>(null);
  const counter = useRef(0);
  const end = useRef<HTMLDivElement>(null);

  const ask = async (text: string) => {
    const q = text.trim();
    if (!q || !ready || busy) return;
    const id = ++counter.current;
    setTurns((t) => [...t, { id, question: q }]);
    setQuestion("");
    setBusy(true);
    try {
      const answer = await api.post<Answer>("/v1/assistant/questions", { question: q, sessionId: session.current, pageContext: page?.context, model: choice.current });
      session.current = answer.sessionId;
      setTurns((t) => t.map((x) => (x.id === id ? { ...x, answer } : x)));
      if (answer.tools.some((tool) => tool.succeeded && PROPOSAL_TOOLS.has(tool.tool))) onProposal();
    } catch (error) {
      setTurns((t) => t.map((x) => (x.id === id ? { ...x, error: error as Error } : x)));
    } finally {
      setBusy(false);
      setTimeout(() => end.current?.scrollIntoView({ behavior: "smooth", block: "nearest" }), 50);
    }
  };
  const submit = (e: FormEvent) => {
    e.preventDefault();
    void ask(question);
  };
  const onKey = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === "Enter" && !e.shiftKey) {
      e.preventDefault();
      void ask(question);
    }
  };

  return (
    <Card className={page ? "flex min-h-0 flex-1 flex-col border-0" : "flex min-h-[420px] flex-col"}>
      <CardHeader
        title={<span className="flex items-center gap-1.5"><Bot className="size-4" aria-hidden />{page?.label ?? "Assistant"}</span>}
        description={page ? undefined : "Answers only from documents and records you may access, with citations. It can prepare proposals but never records anything itself."}
        action={
          <Button variant="ghost" size="sm" disabled={busy || turns.length === 0} onClick={() => { session.current = null; setTurns([]); }}>
            <RotateCcw />New chat
          </Button>
        }
      />
      <div className={page ? "min-h-0 flex-1 space-y-4 overflow-y-auto p-3" : "max-h-[560px] flex-1 space-y-4 overflow-y-auto p-4"}>
        {turns.length === 0 && (
          <div className="space-y-3 py-6 text-center">
            <Bot className="mx-auto size-6 text-muted-foreground" aria-hidden />
            <p className="text-sm font-medium">{page ? "What would you like to know about this page?" : "What would you like to know?"}</p>
            <div className="mx-auto flex max-w-xl flex-wrap justify-center gap-2">
              {suggestions.map((s) => (
                <button key={s} type="button" disabled={!ready} onClick={() => void ask(s)}
                  className="rounded-full border bg-background px-3 py-1 text-[12.5px] hover:bg-muted disabled:opacity-50">{s}</button>
              ))}
            </div>
          </div>
        )}
        {turns.map((t) => (
          <div key={t.id} className="space-y-2">
            <div className="ml-auto w-fit max-w-[85%] rounded-lg bg-primary px-3 py-2 text-[13.5px] text-primary-foreground">{t.question}</div>
            <div className="max-w-[92%] rounded-lg border bg-card px-3 py-2.5">
              {t.answer ? <AnswerCard answer={t.answer} /> : t.error ? <Problem error={t.error} /> : (
                <p className="flex items-center gap-2 text-[13px] text-muted-foreground"><Loader2 className="size-4 animate-spin" aria-hidden />Searching permitted sources…</p>
              )}
            </div>
          </div>
        ))}
        <div ref={end} />
      </div>
      <form className="space-y-1.5 border-t p-3" onSubmit={submit}>
        <div className="flex items-end gap-2">
          <textarea
            aria-label="Question"
            value={question}
            onChange={(e) => setQuestion(e.target.value)}
            onKeyDown={onKey}
            maxLength={1500}
            rows={2}
            disabled={!ready}
            placeholder={ready ? "Type your question… (Enter sends, Shift+Enter adds a line)" : "The model is not configured yet"}
            className="min-h-[42px] w-full min-w-0 resize-y rounded-md border border-input bg-card px-2.5 py-2 text-[13px] placeholder:text-muted-foreground disabled:opacity-60"
          />
          <Button type="submit" size="icon" disabled={!ready || busy || !question.trim()} aria-label="Send">
            {busy ? <Loader2 className="animate-spin" /> : <SendHorizontal />}
          </Button>
        </div>
        {choice.options.length > 1 && (
          <div className="flex items-center gap-2 text-[11.5px] text-muted-foreground">
            <Cpu className="size-3.5" aria-hidden />
            <select
              aria-label="Model"
              value={choice.current}
              disabled={busy}
              onChange={(e) => { choice.choose(e.target.value); session.current = null; setTurns([]); }}
              className="h-7 rounded-md border border-input bg-card px-1.5 text-[12px] text-foreground"
            >
              {choice.options.map((m) => (
                <option key={m.id} value={m.id} disabled={!m.ready}>{m.label}{m.ready ? "" : " (unavailable)"}</option>
              ))}
            </select>
            <span>{choice.current === "local" ? "Runs on this computer; document search still needs Gemini." : "Falls back to the local model if Gemini is unreachable."} Changing the model starts a new chat.</span>
          </div>
        )}
      </form>
    </Card>
  );
}

async function uploadDocument(form: FormData) {
  // Multipart upload; the JSON api helper cannot send FormData.
  const { data } = await (await getSupabase()).auth.getSession();
  const response = await fetch(`${import.meta.env.VITE_API_BASE_URL || "/api"}/v1/knowledge/documents`, {
    method: "POST",
    headers: data.session ? { Authorization: `Bearer ${data.session.access_token}` } : {},
    body: form,
  });
  if (!response.ok) {
    const problem = (await response.json().catch(() => null)) as ProblemDetails | null;
    throw new ApiError(problem ?? { title: "Upload failed", status: response.status } as ProblemDetails);
  }
}

/** AI01/AI02: Administrator-only document lifecycle (upload → indexed → activate). */
function KnowledgeAdmin() {
  const [docs, setDocs] = useState<Doc[] | null>(null);
  const [error, setError] = useState<Error | null>(null);
  const [working, setWorking] = useState(false);
  const [roles, setRoles] = useState<string[]>(["Administrator", "Manager"]);
  const fileRef = useRef<HTMLInputElement>(null);
  const titleRef = useRef<HTMLInputElement>(null);
  const versionRef = useRef<HTMLInputElement>(null);

  const load = useCallback(async () => {
    try {
      setDocs(await api.get<Doc[]>("/v1/knowledge/documents"));
    } catch (e) {
      setError(e as Error);
    }
  }, []);
  useEffect(() => {
    void load();
  }, [load]);
  const pending = docs?.some((d) => d.versions.some((v) => v.indexingQueued || v.status === "Queued" || v.status === "Indexing")) ?? false;
  useEffect(() => {
    if (!pending) return;
    const timer = setInterval(() => void load(), 2000);
    return () => clearInterval(timer);
  }, [pending, load]);

  const run = async (action: () => Promise<unknown>) => {
    setError(null);
    setWorking(true);
    try {
      await action();
    } catch (e) {
      setError(e as Error);
    } finally {
      setWorking(false);
      void load();
    }
  };
  const upload = (e: FormEvent) => {
    e.preventDefault();
    const file = fileRef.current?.files?.[0];
    if (!file) return setError(new Error("Choose a .txt or .md file."));
    const form = new FormData();
    form.append("file", file);
    form.append("title", titleRef.current?.value ?? "");
    form.append("version", versionRef.current?.value ?? "");
    form.append("roles", roles.join(","));
    void run(async () => {
      await uploadDocument(form);
      if (fileRef.current) fileRef.current.value = "";
    });
  };

  return (
    <Card>
      <CardHeader
        title={<span className="flex items-center gap-1.5"><FileText className="size-4" aria-hidden />Knowledge base</span>}
        description="Upload → indexed → Activate. Only active versions are searched."
        action={<Button variant="ghost" size="sm" disabled={working} onClick={() => void run(() => api.post("/v1/knowledge/demo-corpus"))}>Demo documents</Button>}
      />
      <div className="space-y-3 p-4">
        {error && <Problem error={error} />}
        {docs?.length === 0 && <p className="text-[12.5px] text-muted-foreground">No documents yet. Use “Demo documents” to add the synthetic policies.</p>}
        <ul className="space-y-2">
          {docs?.flatMap((d) =>
            d.versions.map((v) => (
              <li key={v.versionId} className="rounded-md border px-2.5 py-2 text-[12.5px]">
                <div className="flex items-start justify-between gap-2">
                  <div className="min-w-0">
                    <p className="truncate font-medium">{d.title} <span className="text-muted-foreground">v{v.version}</span></p>
                    <p className="truncate text-[11.5px] text-muted-foreground">{v.passageCount} passages · {v.roles.join(", ")}</p>
                    {v.failureCode && <p className="text-[11.5px] text-bad">{v.failureCode}</p>}
                    {v.needsReindex && <p className="text-[11.5px] text-warn">Model changed; re-index this version.</p>}
                  </div>
                  <Badge tone={VERSION_TONES[v.status] ?? "neutral"}>{v.indexingQueued && v.status !== "Queued" ? "Indexing" : v.status === "Deactivated" ? "Inactive" : v.status}</Badge>
                </div>
                <div className="mt-1.5 flex flex-wrap gap-1.5">
                  {v.status === "Ready" && <Button size="sm" disabled={working} onClick={() => void run(() => api.post(`/v1/knowledge/versions/${v.versionId}/activate`))}>Activate</Button>}
                  {v.status === "Active" && <Button size="sm" variant="ghost" disabled={working} onClick={() => void run(() => api.post(`/v1/knowledge/versions/${v.versionId}/deactivate`))}>Deactivate</Button>}
                  {(v.status === "Failed" || (v.needsReindex && (v.status === "Ready" || v.status === "Active"))) && !v.indexingQueued && (
                    <Button size="sm" variant="ghost" disabled={working} onClick={() => void run(() => api.post(`/v1/knowledge/versions/${v.versionId}/index`))}>Re-index</Button>
                  )}
                </div>
              </li>
            )),
          )}
        </ul>
        <form onSubmit={upload} className="space-y-2 border-t pt-3">
          <p className="text-[12.5px] font-medium">Upload document (.txt / .md)</p>
          <input ref={fileRef} type="file" accept=".txt,.md" aria-label="Document file" className="block w-full text-[12.5px]" />
          <div className="flex gap-2">
            <Input ref={titleRef} placeholder="Title" aria-label="Title" />
            <Input ref={versionRef} placeholder="Version" aria-label="Version" className="w-24" />
          </div>
          <fieldset className="grid grid-cols-2 gap-x-2 gap-y-1 text-[12px]">
            <legend className="mb-1 text-[11.5px] text-muted-foreground">Who can read it?</legend>
            {ERP_ROLES.map((r) => (
              <label key={r} className="flex items-center gap-1.5">
                <input type="checkbox" checked={roles.includes(r)} onChange={(e) => setRoles((all) => (e.target.checked ? [...all, r] : all.filter((x) => x !== r)))} />
                {r}
              </label>
            ))}
          </fieldset>
          <Button type="submit" size="sm" disabled={working}><Upload />Upload</Button>
        </form>
      </div>
    </Card>
  );
}

function suggestionsFor(can: (p: "stock.read" | "purchase.write" | "finance.read") => boolean, hasEmployee: boolean) {
  const list = ["Does a purchase draft prepared by the AI assistant still need approval?"];
  if (can("stock.read")) list.push("How much DEMO-RAW stock is in each warehouse?");
  if (hasEmployee) list.push("How many leave days do I have left this year?");
  if (can("finance.read")) list.push("How many invoices were issued and what is the total?");
  list.push("What is the company's remote work policy?");
  return list.slice(0, 4);
}

function useModelStatus() {
  const [status, setStatus] = useState<ModelStatus | null>(null);
  const [statusError, setStatusError] = useState<Error | null>(null);
  useEffect(() => {
    let active = true;
    api.get<ModelStatus>("/v1/assistant/status").then(s => { if (active) setStatus(s); }, e => { if (active) setStatusError(e); });
    return () => { active = false; };
  }, []);
  return { status, statusError };
}

export function PageAssistantChat({ page }: { page: AssistantPage }) {
  const { status, statusError } = useModelStatus();
  const [proposal, setProposal] = useState(false);
  return (
    <>
      {statusError && <Problem error={statusError} />}
      {status && !status.ready && <ErrorNote>{status.detail}</ErrorNote>}
      {!status && !statusError && <p className="p-3 text-xs text-muted-foreground" role="status">Connecting to assistant…</p>}
      <Chat ready={status?.ready ?? false} page={page} suggestions={page.suggestions} models={status?.models} onProposal={() => setProposal(true)} />
      {proposal && <Link className="border-t px-4 py-3 text-sm font-medium text-primary hover:underline" to="/assistant">Review my proposals →</Link>}
    </>
  );
}

function LiveAssistant() {
  const { actor, can } = useAuth();
  const { status, statusError } = useModelStatus();
  const [proposalTick, setProposalTick] = useState(0);
  const ready = status?.ready ?? false;

  return (
    <>
      <PageHeader
        title="AI Assistant"
        description="Answers grounded in documents and the ERP data you are authorised to see."
        actions={status ? (ready ? <Badge tone="ok">Model ready</Badge> : <Badge tone="warn">Model not configured</Badge>) : null}
      />
      <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_300px]">
        <div className="space-y-4">
          {statusError && <Problem error={statusError} />}
          {status && !ready && <ErrorNote>{status.detail}</ErrorNote>}
          <Chat ready={ready} suggestions={suggestionsFor(can, Boolean(actor?.employeeId))} models={status?.models} onProposal={() => setProposalTick((n) => n + 1)} />
          <ProposalPanel reloadKey={proposalTick} />
        </div>
        <div className="space-y-4">
          {status && (
            <Card>
              <CardHeader title="Model" />
              <div className="space-y-1 p-4 text-[12.5px]">
                <p>{status.provider} · {status.generationModel}</p>
                <p className="text-muted-foreground">Embeddings: {status.embeddingModel}</p>
              </div>
            </Card>
          )}
          {(apiCapabilities().has("commerce.purchase-draft") || apiCapabilities().has("commerce.purchase")) && (
            <DocumentProposalCard onProposal={() => setProposalTick((n) => n + 1)} />
          )}
          <Capabilities />
          {actor?.role === "admin" && <KnowledgeAdmin />}
        </div>
      </div>
    </>
  );
}

function Capabilities() {
  return (
    <>
      <Card>
        <CardHeader title={<span className="flex items-center gap-1.5"><FileText className="size-4" aria-hidden />Data it can read</span>} description="Your current permissions are checked on every call." />
        <ul className="space-y-1.5 p-4 text-[13px]">{READ_TOOLS.map((item) => <li key={item}>{item}</li>)}</ul>
      </Card>
      <Card>
        <CardHeader title={<span className="flex items-center gap-1.5"><ShieldCheck className="size-4" aria-hidden />Actions it can propose</span>} description="Nothing is recorded without your confirmation." />
        <ul className="space-y-1.5 p-4 text-[13px]">{WRITE_ACTIONS.map((item) => <li key={item}>{item}</li>)}</ul>
      </Card>
    </>
  );
}

/** Live mode talks to the S09 assistant; demo mode has no backend, so no sample AI output is generated. */
export function AssistantPage() {
  if (LIVE) return <LiveAssistant />;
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
        </div>
        <div className="space-y-4">
          <Capabilities />
        </div>
      </div>
    </>
  );
}
