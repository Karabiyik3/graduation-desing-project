import { Fragment, useRef, useState, type FormEvent, type KeyboardEvent, type ReactNode } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Bot, Database, FileText, Loader2, RotateCcw, SendHorizontal, ShieldCheck, Upload } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Badge } from "@/components/ui/kit";
import { api, ApiError } from "@/lib/api";
import { getSupabase } from "@/lib/supabase";
import type { ProblemDetails } from "@/types";
import { allowed, Issue, type Profile } from "./shared";

/* S09 Knowledge and AI — canlı asistan ekranı (Cem). Backend: /api/v1/assistant/*, /api/v1/knowledge/* */

interface Citation {
    sourceReferenceId: string;
    label: string;
    kind: "document" | "erp";
    title: string;
    detail: string;
    excerpt: string | null;
    queriedAtUtc: string | null;
}
interface ToolTrace {
    tool: string;
    label: string | null;
    succeeded: boolean;
    code: string | null;
}
interface Answer {
    sessionId: string;
    messageId: string;
    answer: string;
    grounded: boolean;
    citations: Citation[];
    tools: ToolTrace[];
    modelId: string;
    answeredAtUtc: string;
}
interface Source {
    documentTitle: string;
    version: string;
    versionStatus: string;
    isCurrentVersion: boolean;
    location: string;
    content: string;
}
interface Status {
    provider: string;
    generationModel: string;
    embeddingModel: string;
    ready: boolean;
    detail: string;
}
interface DocVersion {
    versionId: string;
    version: string;
    status: string;
    fileName: string;
    failureCode: string | null;
    embeddingModel: string | null;
    needsReindex: boolean;
    passageCount: number;
    roles: string[];
    indexingQueued: boolean;
}
interface Doc {
    documentId: string;
    title: string;
    versions: DocVersion[];
}
type Turn = { id: number; question: string; answer?: Answer; error?: Error };

const ROLES = [
    "Administrator",
    "Manager",
    "Sales Officer",
    "Purchasing Officer",
    "Warehouse Officer",
    "Accountant",
    "Production Planner",
    "HR Officer",
    "Employee",
];
const TOOL_NAMES: Record<string, string> = {
    search_documents: "Document search",
    get_stock: "Stock status",
    get_material_requirements: "Material requirements",
    get_financial_summary: "Financial summary",
    get_my_leave: "My leave balance",
    get_energy_indicators: "Energy indicators",
};
const VERSION_STATUS: Record<string, [string, "ok" | "warn" | "bad" | "info" | "neutral"]> = {
    Queued: ["Queued", "warn"],
    Indexing: ["Indexing", "warn"],
    Ready: ["Ready", "info"],
    Active: ["Active", "ok"],
    Superseded: ["Superseded", "neutral"],
    Failed: ["Failed", "bad"],
    Deactivated: ["Inactive", "neutral"],
};

function readableTools(p: Profile) {
    const list = ["Company documents you may access"];
    if (allowed(p, "inventory.read")) list.push("Stock status");
    if (allowed(p, "production.manage", "production.detail")) list.push("Material requirements and shortages");
    if (allowed(p, "finance.summary", "finance.detail")) list.push("Permitted financial summary");
    if (allowed(p, "hr.own") && p.employeeId) list.push("Your own leave balance");
    if (allowed(p, "energy.read", "energy.batch", "energy.warehouse")) list.push("Energy indicators");
    return list;
}

function suggestions(p: Profile) {
    const list = ["Does a purchase draft prepared by the AI assistant still need approval?"];
    if (allowed(p, "inventory.read")) list.push("How much DEMO-RAW stock is in each warehouse?");
    if (allowed(p, "hr.own") && p.employeeId) list.push("How many leave days do I have left this year?");
    if (allowed(p, "finance.summary", "finance.detail")) list.push("How many invoices were issued and what is the total?");
    list.push("What is the company's remote work policy?");
    return list.slice(0, 4);
}

/** Cevaptaki [P1] / [T2] işaretlerini tıklanabilir küçük etiketlere çevirir. */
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
                        <button
                            key={label}
                            type="button"
                            onClick={() => onOpen(citation)}
                            className="mx-0.5 rounded bg-info-soft px-1 text-[11px] font-medium text-info hover:underline"
                            title={citation.title}
                        >
                            {label}
                        </button>
                    ) : (
                        <span key={label} className="mx-0.5 rounded bg-muted px-1 text-[11px] text-muted-foreground" title="Unverified source">
                            {label}?
                        </span>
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
        if (citation.kind !== "document") {
            setOpen({ citation });
            return;
        }
        setOpen({ citation });
        try {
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
            <AnswerText text={answer.answer} citations={answer.citations} onOpen={show} />
            {answer.citations.length > 0 && (
                <div className="space-y-1.5">
                    {answer.citations.map((c) => (
                        <button
                            key={c.sourceReferenceId}
                            type="button"
                            onClick={() => void show(c)}
                            className="flex w-full items-start gap-2 rounded-md border bg-background px-2.5 py-1.5 text-left text-[12.5px] hover:bg-muted"
                        >
                            {c.kind === "document" ? <FileText className="mt-0.5 size-3.5 shrink-0" aria-hidden /> : <Database className="mt-0.5 size-3.5 shrink-0" aria-hidden />}
                            <span className="min-w-0">
                                <span className="font-medium">
                                    [{c.label}] {c.title}
                                </span>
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
                            {open.citation.queriedAtUtc && (
                                <p className="text-muted-foreground">Queried at: {new Date(open.citation.queriedAtUtc).toLocaleString("en-GB")}</p>
                            )}
                        </>
                    ) : open.error ? (
                        <Issue error={open.error} />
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

function Chat({ person }: { person: Profile }) {
    const [turns, setTurns] = useState<Turn[]>([]);
    const [question, setQuestion] = useState("");
    const [busy, setBusy] = useState(false);
    const session = useRef<string | null>(null);
    const counter = useRef(0);
    const end = useRef<HTMLDivElement>(null);

    const ask = async (text: string) => {
        const q = text.trim();
        if (!q || busy) return;
        const id = ++counter.current;
        setTurns((t) => [...t, { id, question: q }]);
        setQuestion("");
        setBusy(true);
        try {
            const answer = await api.post<Answer>("/v1/assistant/questions", { question: q, sessionId: session.current });
            session.current = answer.sessionId;
            setTurns((t) => t.map((x) => (x.id === id ? { ...x, answer } : x)));
        } catch (error) {
            setTurns((t) => t.map((x) => (x.id === id ? { ...x, error: error as Error } : x)));
        } finally {
            setBusy(false);
            setTimeout(() => end.current?.scrollIntoView({ behavior: "smooth" }), 50);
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
        <Card className="flex min-h-[520px] flex-col">
            <CardHeader
                title={<span className="flex items-center gap-1.5"><Bot className="size-4" aria-hidden />Assistant</span>}
                description="Answers only from documents and records you may access, with citations."
                action={
                    <Button
                        variant="outline"
                        size="sm"
                        disabled={busy || turns.length === 0}
                        onClick={() => {
                            session.current = null;
                            setTurns([]);
                        }}
                    >
                        <RotateCcw /> New chat
                    </Button>
                }
            />
            <div className="flex-1 space-y-4 overflow-y-auto p-4">
                {turns.length === 0 && (
                    <div className="space-y-3 py-6 text-center">
                        <Bot className="mx-auto size-6 text-muted-foreground" aria-hidden />
                        <p className="text-sm font-medium">What would you like to know?</p>
                        <div className="mx-auto flex max-w-xl flex-wrap justify-center gap-2">
                            {suggestions(person).map((s) => (
                                <button key={s} type="button" onClick={() => void ask(s)} className="rounded-full border bg-background px-3 py-1 text-[12.5px] hover:bg-muted">
                                    {s}
                                </button>
                            ))}
                        </div>
                    </div>
                )}
                {turns.map((t) => (
                    <div key={t.id} className="space-y-2">
                        <div className="ml-auto w-fit max-w-[85%] rounded-lg bg-primary px-3 py-2 text-[13.5px] text-primary-foreground">{t.question}</div>
                        <div className="max-w-[92%] rounded-lg border bg-card px-3 py-2.5">
                            {t.answer ? (
                                <AnswerCard answer={t.answer} />
                            ) : t.error ? (
                                <Issue error={t.error} />
                            ) : (
                                <p className="flex items-center gap-2 text-[13px] text-muted-foreground">
                                    <Loader2 className="size-4 animate-spin" aria-hidden /> Searching permitted sources…
                                </p>
                            )}
                        </div>
                    </div>
                ))}
                <div ref={end} />
            </div>
            <form className="flex items-end gap-2 border-t p-3" onSubmit={submit}>
                <textarea
                    aria-label="Question"
                    value={question}
                    onChange={(e) => setQuestion(e.target.value)}
                    onKeyDown={onKey}
                    maxLength={1500}
                    rows={2}
                    placeholder="Type your question… (Enter sends, Shift+Enter adds a line)"
                    className="min-h-[42px] w-full min-w-0 resize-y rounded-md border border-input bg-card px-2.5 py-2 text-[13px] placeholder:text-muted-foreground"
                />
                <Button type="submit" size="icon" disabled={busy || !question.trim()} aria-label="Send">
                    {busy ? <Loader2 className="animate-spin" /> : <SendHorizontal />}
                </Button>
            </form>
        </Card>
    );
}

async function uploadDocument(form: FormData) {
    const supabase = await getSupabase();
    const { data } = await supabase.auth.getSession();
    const response = await fetch(`${import.meta.env.VITE_API_BASE_URL || "/api"}/v1/knowledge/documents`, {
        method: "POST",
        headers: data.session ? { Authorization: `Bearer ${data.session.access_token}` } : {},
        body: form,
    });
    if (!response.ok) {
        const problem = (await response.json().catch(() => null)) as ProblemDetails | null;
        throw new ApiError(problem ?? { title: "Upload failed", status: response.status });
    }
}

function KnowledgeAdmin() {
    const cache = useQueryClient();
    const docs = useQuery({
        queryKey: ["knowledge-documents"],
        queryFn: () => api.get<Doc[]>("/v1/knowledge/documents"),
        refetchInterval: (q) =>
            q.state.data?.some((d) => d.versions.some((v) => v.indexingQueued || v.status === "Queued" || v.status === "Indexing")) ? 2000 : false,
    });
    const [error, setError] = useState<Error | null>(null);
    const [working, setWorking] = useState(false);
    const [roles, setRoles] = useState<string[]>(["Administrator", "Manager"]);
    const fileRef = useRef<HTMLInputElement>(null);
    const titleRef = useRef<HTMLInputElement>(null);
    const versionRef = useRef<HTMLInputElement>(null);

    const run = async (action: () => Promise<unknown>) => {
        setError(null);
        setWorking(true);
        try {
            await action();
        } catch (e) {
            setError(e as Error);
        } finally {
            setWorking(false);
            void cache.invalidateQueries({ queryKey: ["knowledge-documents"] });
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
                description="Upload → indexed → Activate. Only the active version is searched."
                action={
                    <Button variant="outline" size="sm" disabled={working} onClick={() => void run(() => api.post("/v1/knowledge/demo-corpus"))}>
                        Demo documents
                    </Button>
                }
            />
            <div className="space-y-3 p-4">
                {error && <Issue error={error} />}
                {docs.error && <Issue error={docs.error} />}
                {docs.data?.length === 0 && <p className="text-[12.5px] text-muted-foreground">No documents yet. Use “Demo documents” to add the synthetic policies.</p>}
                <ul className="space-y-2">
                    {docs.data?.flatMap((d) =>
                        d.versions.map((v) => {
                            const [label, tone] = VERSION_STATUS[v.status] ?? [v.status, "neutral"];
                            return (
                                <li key={v.versionId} className="rounded-md border px-2.5 py-2 text-[12.5px]">
                                    <div className="flex items-start justify-between gap-2">
                                        <div className="min-w-0">
                                            <p className="truncate font-medium">
                                                {d.title} <span className="text-muted-foreground">v{v.version}</span>
                                            </p>
                                            <p className="truncate text-[11.5px] text-muted-foreground">
                                                {v.passageCount} passages · {v.roles.join(", ")}
                                            </p>
                                            {v.failureCode && <p className="text-[11.5px] text-bad">{v.failureCode}</p>}
                                            {v.needsReindex && <p className="text-[11.5px] text-warn">Model changed; re-index this version.</p>}
                                        </div>
                                        <Badge tone={tone}>{v.indexingQueued && v.status !== "Queued" ? "Indexing" : label}</Badge>
                                    </div>
                                    <div className="mt-1.5 flex flex-wrap gap-1.5">
                                        {v.status === "Ready" && (
                                            <Button size="sm" disabled={working} onClick={() => void run(() => api.post(`/v1/knowledge/versions/${v.versionId}/activate`))}>
                                                Activate
                                            </Button>
                                        )}
                                        {v.status === "Active" && (
                                            <Button size="sm" variant="outline" disabled={working} onClick={() => void run(() => api.post(`/v1/knowledge/versions/${v.versionId}/deactivate`))}>
                                                Deactivate
                                            </Button>
                                        )}
                                        {(v.status === "Failed" || (v.needsReindex && (v.status === "Ready" || v.status === "Active"))) && !v.indexingQueued && (
                                            <Button size="sm" variant="outline" disabled={working} onClick={() => void run(() => api.post(`/v1/knowledge/versions/${v.versionId}/index`))}>
                                                Re-index
                                            </Button>
                                        )}
                                    </div>
                                </li>
                            );
                        }),
                    )}
                </ul>
                <form onSubmit={upload} className="space-y-2 border-t pt-3">
                    <p className="text-[12.5px] font-medium">Upload document (.txt / .md)</p>
                    <input ref={fileRef} type="file" accept=".txt,.md" className="block w-full text-[12.5px]" />
                    <div className="flex gap-2">
                        <Input ref={titleRef} placeholder="Title" aria-label="Title" />
                        <Input ref={versionRef} placeholder="Version" aria-label="Version" className="w-24" />
                    </div>
                    <fieldset className="grid grid-cols-2 gap-x-2 gap-y-1 text-[12px]">
                        <legend className="mb-1 text-[11.5px] text-muted-foreground">Who can read it?</legend>
                        {ROLES.map((r) => (
                            <label key={r} className="flex items-center gap-1.5">
                                <input
                                    type="checkbox"
                                    checked={roles.includes(r)}
                                    onChange={(e) => setRoles((all) => (e.target.checked ? [...all, r] : all.filter((x) => x !== r)))}
                                />
                                {r}
                            </label>
                        ))}
                    </fieldset>
                    <Button type="submit" size="sm" disabled={working}>
                        <Upload /> Upload
                    </Button>
                </form>
            </div>
        </Card>
    );
}

export function AssistantScreen({ person }: { person: Profile }) {
    const status = useQuery({ queryKey: ["assistant-status"], queryFn: () => api.get<Status>("/v1/assistant/status") });
    return (
        <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_320px]">
            <Chat person={person} />
            <div className="space-y-4">
                <Card>
                    <CardHeader
                        title="Model"
                        action={status.data && (status.data.ready ? <Badge tone="ok">Ready</Badge> : <Badge tone="warn">Setup needed</Badge>)}
                    />
                    <div className="space-y-1 p-4 text-[12.5px]">
                        {status.error && <Issue error={status.error} />}
                        {status.data && (
                            <>
                                <p>
                                    {status.data.provider} · {status.data.generationModel}
                                </p>
                                <p className="text-muted-foreground">Embeddings: {status.data.embeddingModel}</p>
                                {!status.data.ready && <p className="text-warn">{status.data.detail}</p>}
                            </>
                        )}
                    </div>
                </Card>
                <Card>
                    <CardHeader
                        title={<span className="flex items-center gap-1.5"><ShieldCheck className="size-4" aria-hidden />Data it can read</span>}
                        description="Your current permissions are re-checked on the server for every call."
                    />
                    <ul className="space-y-1 p-4 text-[12.5px]">
                        {readableTools(person).map((t) => (
                            <li key={t}>{t}</li>
                        ))}
                    </ul>
                    <p className="border-t px-4 py-2.5 text-[11.5px] text-muted-foreground">
                        The assistant never creates or approves records. Purchase-draft and leave-request proposals come in the next step.
                    </p>
                </Card>
                {person.roles.includes("Administrator") && <KnowledgeAdmin />}
            </div>
        </div>
    );
}
