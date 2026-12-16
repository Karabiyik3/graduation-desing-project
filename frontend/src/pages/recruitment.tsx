import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { ArrowLeft, CalendarClock, Download, FileUp, Pencil, Plus, Star, Trash2, Video, Check, X } from "lucide-react";
import { AddToCalendar, useIntegrations } from "@/lib/integrations";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { Modal, ModalFooter } from "@/components/ui/dialogs";
import { Input, Select, Textarea } from "@/components/ui/input";
import { Badge, DefinitionList, EmptyState, ErrorNote, PageHeader, Stat, StatGrid, StatusBadge, attempt, toast, useSubmit } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import { ApiError, api, apiBlob } from "@/lib/api";
import { dateTime } from "@/lib/format";
import { LIVE } from "@/lib/mode";
import { CandidateAiSummary, KeywordSuggestions, SimilarityCell, useAiMatch } from "@/components/recruitment-ai";

interface KeywordRule { keyword: string; synonyms: string[]; weight: number; required: boolean }
interface Posting { id: string; title: string; description: string; status: "Draft" | "Open" | "Closed"; minScore: number; keywords: KeywordRule[]; version: number; createdAt: string; applications: number }
interface Application {
  id: string; postingId: string; candidateName: string; email: string | null; fileName: string; fileSize: number; extractionStatus: "Extracted" | "Unreadable";
  status: "New" | "Screened" | "Shortlisted" | "Interview" | "Rejected" | "Hired"; score: number | null; version: number; createdAt: string;
  band: "Strong" | "Medium" | "Weak" | "Unscored" | null; recommendation: "Review" | "EliminationCandidate" | "ManualReview" | null; decisionNote: string | null;
  interviewStart: string | null; interviewEnd: string | null; interviewLocation: string | null; meetingUrl: string | null;
  interviewScore?: number | null; interviewNote?: string | null; anonymizedAt?: string | null;
}
interface Screening { score: number | null; band: string; recommendation: string; matched: { keyword: string; term: string; weight: number; required: boolean; snippet: string }[]; missing: string[]; flags: string[]; computedAt: string }

const RECOMMENDATION: Record<string, { label: string; tone: "bad" | "warn" | "neutral" }> = {
  EliminationCandidate: { label: "Elimination candidate", tone: "bad" },
  ManualReview: { label: "Manual review", tone: "warn" },
  Review: { label: "Review", tone: "neutral" },
};
const FLAG_TEXT: Record<string, string> = {
  NoKeywordMatch: "No keyword from the posting appears in the CV.",
  MissingRequired: "At least one required keyword is missing.",
  BelowThreshold: "The score is below the posting's minimum score.",
  Unreadable: "No text could be read, so the CV was not scored.",
};
const decided = (a: Application) => a.status === "Rejected" || a.status === "Hired";

const MAX_BYTES = 2 * 1024 * 1024;
const command = <T,>(path: string, data: unknown, method: "post" | "put" = "post") => api[method]<T>(path, { requestId: crypto.randomUUID(), data });
const message = (error: unknown) => (error instanceof ApiError || error instanceof Error ? error.message : "The action could not be completed.");

function LiveOnly() {
  return (
    <>
      <PageHeader title="Recruitment" description="Job postings, keyword rules and CV screening." />
      <Card>
        <EmptyState title="Recruitment runs in live mode">CV text extraction and storage happen on the ERP server. Start the app with VITE_DATA_MODE=live to use this screen.</EmptyState>
      </Card>
    </>
  );
}

function PostingDialog({ existing, onClose, onSaved }: { existing?: Posting; onClose: () => void; onSaved: (posting: Posting) => void }) {
  const [title, setTitle] = useState(existing?.title ?? "");
  const [description, setDescription] = useState(existing?.description ?? "");
  const [status, setStatus] = useState<Posting["status"]>(existing?.status ?? "Open");
  const [minScore, setMinScore] = useState(String(existing?.minScore ?? 50));
  const [rows, setRows] = useState(() =>
    (existing?.keywords ?? [{ keyword: "", synonyms: [], weight: 3, required: false }]).map((k) => ({ ...k, synonymText: k.synonyms.join(", ") })),
  );
  const { error, submit } = useSubmit(onClose);
  const patch = (index: number, change: Partial<(typeof rows)[number]>) => setRows(rows.map((r, i) => (i === index ? { ...r, ...change } : r)));

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const data = {
      id: existing?.id ?? null, expectedVersion: existing?.version ?? null, title: title.trim(), description: description.trim(), status, minScore: Number(minScore),
      keywords: rows.filter((r) => r.keyword.trim()).map((r) => ({ keyword: r.keyword.trim(), synonyms: r.synonymText.split(",").map((x) => x.trim()).filter(Boolean), weight: r.weight, required: r.required })),
    };
    submit(
      () => (existing ? command<Posting>(`/v1/job-postings/${existing.id}`, data, "put") : command<Posting>("/v1/job-postings", data)).then(onSaved),
      existing ? "Job posting updated." : "Job posting created.",
    );
  }

  return (
    <Modal open wide onClose={onClose} title={existing ? "Edit job posting" : "New job posting"} description="The screening score is calculated from these keywords. Required keywords flag candidates who miss them; nobody is rejected automatically.">
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="grid gap-3 sm:grid-cols-[1fr_120px_100px]">
          <div className="space-y-1">
            <Label htmlFor="posting-title" className="text-xs">Title</Label>
            <Input id="posting-title" required value={title} onChange={(e) => setTitle(e.target.value)} />
          </div>
          <div className="space-y-1">
            <Label htmlFor="posting-status" className="text-xs">Status</Label>
            <Select id="posting-status" value={status} onChange={(e) => setStatus(e.target.value as Posting["status"])}>
              <option>Draft</option><option>Open</option><option>Closed</option>
            </Select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="posting-min" className="text-xs">Min. score</Label>
            <Input id="posting-min" type="number" min="0" max="100" required value={minScore} onChange={(e) => setMinScore(e.target.value)} />
          </div>
        </div>
        <div className="space-y-1">
          <Label htmlFor="posting-description" className="text-xs">Description</Label>
          <Textarea id="posting-description" rows={4} value={description} onChange={(e) => setDescription(e.target.value)} />
        </div>
        <fieldset className="space-y-1.5">
          <legend className="mb-1 text-xs font-medium">Keywords</legend>
          <div className="grid grid-cols-[1fr_1.3fr_64px_80px_32px] gap-1.5 text-[11px] text-muted-foreground">
            <span>Keyword</span><span>Synonyms (comma separated)</span><span>Weight</span><span>Required</span><span />
          </div>
          {rows.map((row, index) => (
            <div key={index} className="grid grid-cols-[1fr_1.3fr_64px_80px_32px] items-center gap-1.5">
              <Input aria-label="Keyword" value={row.keyword} onChange={(e) => patch(index, { keyword: e.target.value })} />
              <Input aria-label="Synonyms" value={row.synonymText} onChange={(e) => patch(index, { synonymText: e.target.value })} />
              <Select aria-label="Weight" value={row.weight} onChange={(e) => patch(index, { weight: Number(e.target.value) })}>
                {[1, 2, 3, 4, 5].map((w) => <option key={w} value={w}>{w}</option>)}
              </Select>
              <label className="flex items-center gap-1.5 text-[13px]">
                <input type="checkbox" checked={row.required} onChange={(e) => patch(index, { required: e.target.checked })} />
                Required
              </label>
              <Button variant="ghost" size="icon" className="size-8" aria-label="Remove keyword" disabled={rows.length === 1} onClick={() => setRows(rows.filter((_, i) => i !== index))}><Trash2 /></Button>
            </div>
          ))}
          <Button variant="ghost" size="sm" onClick={() => setRows([...rows, { keyword: "", synonyms: [], synonymText: "", weight: 3, required: false }])}><Plus />Add keyword</Button>
        </fieldset>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel={existing ? "Save posting" : "Create posting"} />
      </form>
    </Modal>
  );
}

export function RecruitmentPage() {
  const navigate = useNavigate();
  const [postings, setPostings] = useState<Posting[]>([]);
  const [creating, setCreating] = useState(false);
  const [retention, setRetention] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => {
    api.get<{ items: Posting[] }>("/v1/job-postings?pageSize=100").then((page) => { setPostings(page.items); setError(null); }, (err) => setError(message(err)));
  }, []);
  useEffect(() => { if (LIVE) load(); }, [load]);
  if (!LIVE) return <LiveOnly />;

  const columns: Column<Posting>[] = [
    { header: "Title", cell: (p) => <span className="font-medium">{p.title}</span>, sort: (p) => p.title },
    { header: "Status", cell: (p) => <StatusBadge status={p.status} />, sort: (p) => p.status },
    { header: "Keywords", cell: (p) => p.keywords.map((k) => k.keyword).join(", "), optional: true },
    { header: "Min. score", align: "right", mono: true, cell: (p) => p.minScore, optional: true },
    { header: "Applications", align: "right", mono: true, cell: (p) => p.applications, sort: (p) => p.applications },
    { header: "Created", cell: (p) => dateTime(p.createdAt), mono: true, sort: (p) => p.createdAt, optional: true },
  ];
  return (
    <>
      <PageHeader title="Recruitment" description="Job postings, keyword rules and uploaded CVs." actions={<><Button variant="outline" onClick={() => setRetention(true)}>Delete old personal data</Button><Button onClick={() => setCreating(true)}><Plus />New job posting</Button></>} />
      {error && <div className="mb-4"><ErrorNote>{error}</ErrorNote></div>}
      <Card>
        <DataTable caption="Job postings" columns={columns} rows={postings} rowKey={(p) => p.id} onRowClick={(p) => navigate(`/recruitment/${p.id}`)} search={(p) => p.title} searchPlaceholder="Search postings" emptyTitle="No job postings yet" />
      </Card>
      {creating && <PostingDialog onClose={() => setCreating(false)} onSaved={(p) => navigate(`/recruitment/${p.id}`)} />}
      {retention && <RetentionDialog onClose={() => setRetention(false)} onDone={load} />}
    </>
  );
}

/** KVKK: clears name, e-mail, CV text and notes of old rejected applications. */
function RetentionDialog({ onClose, onDone }: { onClose: () => void; onDone: () => void }) {
  const [days, setDays] = useState("365");
  const { error, submit } = useSubmit(onClose);
  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(
      () => command<{ anonymized: number }>("/v1/applications/anonymize", { olderThanDays: Number(days) }).then((r) => { onDone(); return r; }),
      "Old rejected applications anonymized.",
    );
  }
  return (
    <Modal open onClose={onClose} title="Delete personal data" description="Rejected applications older than the period lose the candidate's name, e-mail, CV text and notes. Scores and decisions stay for reporting. This cannot be undone.">
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="space-y-1">
          <Label htmlFor="ret-days" className="text-xs">Keep rejected applications for (days)</Label>
          <Input id="ret-days" type="number" min={30} max={3650} required value={days} onChange={(e) => setDays(e.target.value)} />
        </div>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Anonymize" danger />
      </form>
    </Modal>
  );
}

function EvaluationForm({ application, onDone }: { application: Application; onDone: () => void }) {
  const [score, setScore] = useState(String(application.interviewScore ?? 3));
  const [note, setNote] = useState(application.interviewNote ?? "");
  return (
    <div className="mb-3 flex flex-wrap items-center gap-2 rounded-md border px-3 py-2 text-[13px]">
      <span className="font-medium">Interview score</span>
      <Select aria-label="Interview score" className="h-8 w-20" value={score} onChange={(e) => setScore(e.target.value)}>
        {[1, 2, 3, 4, 5].map((n) => <option key={n} value={n}>{n} / 5</option>)}
      </Select>
      <Input aria-label="Interview note" className="h-8 flex-1" maxLength={160} placeholder="Short note (optional)" value={note} onChange={(e) => setNote(e.target.value)} />
      <Button size="sm" variant="outline" onClick={() => attempt(
        () => command(`/v1/applications/${application.id}/evaluation`, { expectedVersion: application.version, score: Number(score), note: note.trim() || null }).then(onDone),
        "Interview score saved.",
      )}>Save score</Button>
    </div>
  );
}

const readBase64 = (file: File) =>
  new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(",")[1] ?? "");
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(file);
  });

function UploadDialog({ posting, files, onClose, onDone }: { posting: Posting; files: File[]; onClose: () => void; onDone: () => void }) {
  const [rows, setRows] = useState(() => files.map((file) => ({ file, name: file.name.replace(/\.[^.]+$/, "").replace(/[_-]+/g, " "), email: "" })));
  const [busy, setBusy] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    const failed: string[] = [];
    let added = 0;
    for (const row of rows) {
      try {
        if (row.file.size > MAX_BYTES) throw new Error("larger than 2 MB");
        await command(`/v1/job-postings/${posting.id}/applications`, { candidateName: row.name.trim(), email: row.email.trim() || null, fileName: row.file.name, contentBase64: await readBase64(row.file) });
        added += 1;
      } catch (err) {
        failed.push(`${row.file.name}: ${message(err)}`);
      }
    }
    setBusy(false);
    if (added) toast(`${added} CV${added === 1 ? "" : "s"} uploaded.`);
    onDone();
    if (failed.length) setErrors(failed);
    else onClose();
  }

  return (
    <Modal open wide onClose={onClose} title={`Upload CVs · ${posting.title}`} description="PDF, DOCX or TXT, up to 2 MB each. Use synthetic CVs only.">
      <form onSubmit={handleSubmit} className="space-y-3">
        {rows.map((row, index) => (
          <div key={row.file.name + index} className="grid gap-1.5 sm:grid-cols-[1fr_1fr_1fr]">
            <span className="truncate self-center text-[13px]" title={row.file.name}>{row.file.name}</span>
            <Input aria-label="Candidate name" required placeholder="Candidate name" value={row.name} onChange={(e) => setRows(rows.map((r, i) => (i === index ? { ...r, name: e.target.value } : r)))} />
            <Input aria-label="Email" type="email" placeholder="Email (optional)" value={row.email} onChange={(e) => setRows(rows.map((r, i) => (i === index ? { ...r, email: e.target.value } : r)))} />
          </div>
        ))}
        {errors.length > 0 && <ErrorNote>{errors.join(" · ")}</ErrorNote>}
        <div className="mt-4 flex justify-end gap-2">
          <Button variant="ghost" onClick={onClose}>Close</Button>
          <Button type="submit" disabled={busy}>{busy ? "Uploading…" : `Upload ${rows.length} CV${rows.length === 1 ? "" : "s"}`}</Button>
        </div>
      </form>
    </Modal>
  );
}

const pad = (n: number) => String(n).padStart(2, "0");
const localInput = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;

function InterviewDialog({ application, onClose, onDone }: { application: Application; onClose: () => void; onDone: () => void }) {
  const integrations = useIntegrations();
  const tomorrow = new Date();
  tomorrow.setDate(tomorrow.getDate() + 1);
  tomorrow.setHours(10, 0, 0, 0);
  const [start, setStart] = useState(localInput(application.interviewStart ? new Date(application.interviewStart) : tomorrow));
  const [duration, setDuration] = useState("45");
  const [location, setLocation] = useState(application.interviewLocation ?? "");
  const [emailCandidate, setEmailCandidate] = useState(!!application.email);
  const [createMeet, setCreateMeet] = useState(false);
  const { error, submit } = useSubmit(onClose);

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(
      () => command(`/v1/applications/${application.id}/interview`, {
        expectedVersion: application.version, start: new Date(start).toISOString(), durationMinutes: Number(duration),
        location: location.trim() || null, createMeet, emailCandidate: emailCandidate && !createMeet,
      }).then(onDone),
      createMeet ? "Interview scheduled. Google will send the Meet invitation." : emailCandidate ? "Interview scheduled. The invitation is queued." : "Interview scheduled.",
    );
  }

  return (
    <Modal open onClose={onClose} title={`Schedule interview · ${application.candidateName}`} description="Invitations are sent after the change is saved; the candidate gets a calendar file or a Google Meet invitation.">
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="grid grid-cols-[1fr_120px] gap-3">
          <div className="space-y-1">
            <Label htmlFor="iv-start" className="text-xs">Start (your local time)</Label>
            <Input id="iv-start" type="datetime-local" required value={start} onChange={(e) => setStart(e.target.value)} />
          </div>
          <div className="space-y-1">
            <Label htmlFor="iv-duration" className="text-xs">Duration</Label>
            <Select id="iv-duration" value={duration} onChange={(e) => setDuration(e.target.value)}>
              {[30, 45, 60, 90].map((m) => <option key={m} value={m}>{m} min</option>)}
            </Select>
          </div>
        </div>
        <div className="space-y-1">
          <Label htmlFor="iv-location" className="text-xs">Location or note</Label>
          <Input id="iv-location" placeholder="e.g. Meeting room 2" value={location} onChange={(e) => setLocation(e.target.value)} />
        </div>
        <label className="flex items-start gap-2 text-[13px]">
          <input type="checkbox" className="mt-0.5" checked={createMeet} disabled={!integrations?.google || !application.email} onChange={(e) => setCreateMeet(e.target.checked)} />
          <span>
            Create a Google Meet link and invite the candidate
            {!integrations?.google && <span className="block text-xs text-muted-foreground">Needs the Google integration (scripts/google-oauth.py).</span>}
          </span>
        </label>
        <label className="flex items-start gap-2 text-[13px]">
          <input type="checkbox" className="mt-0.5" checked={emailCandidate && !createMeet} disabled={!application.email || createMeet} onChange={(e) => setEmailCandidate(e.target.checked)} />
          <span>
            E-mail the candidate an invitation with a calendar file
            {!application.email && <span className="block text-xs text-muted-foreground">No e-mail address on this application.</span>}
            {application.email && integrations && !integrations.email && <span className="block text-xs text-muted-foreground">E-mail is not configured on the server; the message is logged but not sent.</span>}
          </span>
        </label>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Schedule" />
      </form>
    </Modal>
  );
}

function InterviewSummary({ application, title }: { application: Application; title: string }) {
  if (!application.interviewStart || !application.interviewEnd) return null;
  return (
    <div className="mb-3 flex flex-wrap items-center gap-2 rounded-md border border-dashed px-3 py-2 text-[13px]">
      <CalendarClock className="size-4 text-primary" aria-hidden />
      <span className="font-medium">{dateTime(application.interviewStart)}</span>
      {application.interviewLocation && <span className="text-muted-foreground">· {application.interviewLocation}</span>}
      {application.meetingUrl && (
        <a className="inline-flex items-center gap-1 text-primary hover:underline" href={application.meetingUrl} target="_blank" rel="noreferrer"><Video className="size-3.5" />Google Meet</a>
      )}
      <span className="ml-auto">
        <AddToCalendar event={{ title, details: `Interview with ${application.candidateName}${application.meetingUrl ? `\n${application.meetingUrl}` : ""}`, start: application.interviewStart, end: application.interviewEnd, location: application.meetingUrl ?? application.interviewLocation ?? undefined }} />
      </span>
    </div>
  );
}

function ApplicationModal({ application, onClose, onDecided }: { application: Application; onClose: () => void; onDecided: () => void }) {
  const [scheduling, setScheduling] = useState(false);
  const [text, setText] = useState<string | null>(null);
  const [screening, setScreening] = useState<Screening | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [rejecting, setRejecting] = useState(false);
  const [note, setNote] = useState("");
  useEffect(() => {
    api.get<{ cvText: string; screening: Screening | null }>(`/v1/applications/${application.id}`).then((d) => { setText(d.cvText); setScreening(d.screening); }, (err) => setError(message(err)));
  }, [application.id]);

  const decide = (status: Application["status"], reason?: string) =>
    attempt(
      () => command(`/v1/applications/${application.id}/decision`, { expectedVersion: application.version, status, note: reason ?? null }).then(() => { onDecided(); onClose(); }),
      `Candidate marked as ${status.toLowerCase()}.`,
    );

  async function download() {
    try {
      const url = URL.createObjectURL(await apiBlob(`/v1/applications/${application.id}/file`));
      Object.assign(document.createElement("a"), { href: url, download: application.fileName }).click();
      URL.revokeObjectURL(url);
    } catch (err) {
      toast(message(err), "error");
    }
  }

  return (
    <Modal open wide onClose={onClose} title={application.candidateName} description={`${application.fileName} · ${Math.ceil(application.fileSize / 1024)} KB · uploaded ${dateTime(application.createdAt)}`}>
      <div className="mb-3 flex items-center justify-between gap-2">
        <StatusBadge status={application.extractionStatus === "Extracted" ? "Extracted" : "Unreadable"} />
        {!application.anonymizedAt && <Button variant="outline" size="sm" onClick={() => void download()}><Download />Download original</Button>}
      </div>
      {error && <ErrorNote>{error}</ErrorNote>}
      {screening && (
        <div className="mb-3 space-y-2 rounded-md border p-3 text-[13px]">
          <div className="flex flex-wrap items-center gap-2">
            <span className="num text-lg font-semibold">{screening.score ?? "—"}</span>
            <span className="text-xs text-muted-foreground">/ 100</span>
            <StatusBadge status={screening.band} />
            <Badge tone={RECOMMENDATION[screening.recommendation]?.tone ?? "neutral"}>{RECOMMENDATION[screening.recommendation]?.label ?? screening.recommendation}</Badge>
          </div>
          {screening.flags.map((flag) => <p key={flag} className="text-xs text-warn">{FLAG_TEXT[flag] ?? flag}</p>)}
          {screening.matched.length > 0 && (
            <ul className="space-y-1">
              {screening.matched.map((m) => (
                <li key={m.keyword} className="text-xs">
                  <span className="font-medium text-ok">✓ {m.keyword}</span>
                  {m.term !== m.keyword && <span className="text-muted-foreground"> (as “{m.term}”)</span>}
                  <span className="text-muted-foreground"> ×{m.weight} · {m.snippet}</span>
                </li>
              ))}
            </ul>
          )}
          {screening.missing.length > 0 && <p className="text-xs text-bad">✗ Missing: {screening.missing.join(", ")}</p>}
        </div>
      )}
      <CandidateAiSummary applicationId={application.id} readable={application.extractionStatus === "Extracted"} />
      <InterviewSummary application={application} title={`Interview: ${application.candidateName}`} />
      {application.anonymizedAt && <p className="mb-3 rounded-md bg-muted px-3 py-2 text-xs text-muted-foreground">Personal data removed on {dateTime(application.anonymizedAt)} (retention period).</p>}
      {application.decisionNote && <p className="mb-3 text-xs text-muted-foreground">Decision note: {application.decisionNote}</p>}
      {application.status === "Interview" && <EvaluationForm application={application} onDone={() => { onDecided(); onClose(); }} />}
      {application.status !== "Interview" && application.interviewScore != null && <p className="mb-3 text-xs text-muted-foreground">Interview score: {application.interviewScore} / 5{application.interviewNote ? ` · ${application.interviewNote}` : ""}</p>}
      {scheduling && <InterviewDialog application={application} onClose={() => setScheduling(false)} onDone={() => { onDecided(); onClose(); }} />}
      {!decided(application) && (
        <div className="mb-3 flex flex-wrap items-center gap-2">
          {application.status !== "Shortlisted" && <Button size="sm" variant="outline" onClick={() => decide("Shortlisted")}>Shortlist</Button>}
          <Button size="sm" variant="outline" onClick={() => setScheduling(true)}><CalendarClock />{application.interviewStart ? "Reschedule interview" : "Schedule interview"}</Button>
          {(application.status === "Shortlisted" || application.status === "Interview") && <Button size="sm" onClick={() => decide("Hired", "Hired")}>Mark as hired</Button>}
          {rejecting ? (
            <>
              <Input aria-label="Rejection reason" className="h-8 w-56" placeholder="Reason (required)" value={note} onChange={(e) => setNote(e.target.value)} />
              <Button size="sm" variant="destructive" disabled={!note.trim()} onClick={() => decide("Rejected", note.trim())}>Confirm rejection</Button>
            </>
          ) : (
            <Button size="sm" variant="ghost" onClick={() => setRejecting(true)}>Reject…</Button>
          )}
        </div>
      )}
      {application.extractionStatus === "Unreadable" ? (
        <p className="rounded-md bg-warn-soft px-3 py-2 text-[13px] text-warn">No text could be read from this file (for example a scanned image or a damaged file). Review the original manually.</p>
      ) : (
        <pre className="max-h-[50vh] overflow-y-auto whitespace-pre-wrap rounded-md bg-muted p-3 text-[12.5px] leading-relaxed">{text ?? "Loading…"}</pre>
      )}
    </Modal>
  );
}

function BulkRejectDialog({ posting, candidates, onClose, onDone }: { posting: Posting; candidates: Application[]; onClose: () => void; onDone: () => void }) {
  const [note, setNote] = useState("No required keyword in the CV");
  const { error, submit } = useSubmit(onClose);
  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(
      () => command(`/v1/job-postings/${posting.id}/decisions`, { items: candidates.map((a) => ({ applicationId: a.id, expectedVersion: a.version })), status: "Rejected", note: note.trim() }).then(onDone),
      `${candidates.length} application${candidates.length === 1 ? "" : "s"} rejected.`,
    );
  }
  return (
    <Modal open onClose={onClose} title={`Reject ${candidates.length} elimination candidate${candidates.length === 1 ? "" : "s"}`} description="These CVs have no keyword match or miss a required keyword. Check the list before confirming; the decision cannot be undone.">
      <form onSubmit={handleSubmit} className="space-y-3">
        <ul className="max-h-40 overflow-y-auto rounded-md border text-[13px]">
          {candidates.map((a) => <li key={a.id} className="border-b px-3 py-1.5 last:border-b-0">{a.candidateName} <span className="text-xs text-muted-foreground">· score {a.score ?? "—"}</span></li>)}
        </ul>
        <div className="space-y-1">
          <Label htmlFor="bulk-reason" className="text-xs">Reason</Label>
          <Input id="bulk-reason" required value={note} onChange={(e) => setNote(e.target.value)} />
        </div>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Reject all" danger />
      </form>
    </Modal>
  );
}

export function JobPostingPage() {
  const { id } = useParams();
  const [posting, setPosting] = useState<Posting | null>(null);
  const [applications, setApplications] = useState<Application[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [editing, setEditing] = useState(false);
  const [files, setFiles] = useState<File[] | null>(null);
  const [viewing, setViewing] = useState<Application | null>(null);
  const [filter, setFilter] = useState("");
  const [compare, setCompare] = useState<string[]>([]);
  const [comparing, setComparing] = useState(false);
  const [bulkRejecting, setBulkRejecting] = useState(false);
  const picker = useRef<HTMLInputElement>(null);
  const ai = useAiMatch(LIVE ? id : undefined);

  const load = useCallback(() => {
    Promise.all([api.get<Posting>(`/v1/job-postings/${id}`), api.get<{ items: Application[] }>(`/v1/job-postings/${id}/applications?pageSize=100`)]).then(
      ([p, a]) => { setPosting(p); setApplications(a.items); setError(null); },
      (err) => setError(message(err)),
    );
  }, [id]);
  useEffect(() => { if (LIVE) load(); }, [load]);
  if (!LIVE) return <LiveOnly />;
  if (!posting) return error ? <ErrorNote>{error}</ErrorNote> : <p className="text-[13px] text-muted-foreground">Loading…</p>;

  const best = applications.filter((a) => a.recommendation === "Review" && a.status !== "Rejected").sort((x, y) => (y.score ?? 0) - (x.score ?? 0))[0];
  const eliminate = applications.filter((a) => a.recommendation === "EliminationCandidate" && !decided(a));
  const rows = applications.filter((a) => !filter || (filter === "Open" ? !decided(a) : a.recommendation === filter || a.status === filter));
  const toggle = (id: string) => setCompare((current) => (current.includes(id) ? current.filter((x) => x !== id) : current.length < 3 ? [...current, id] : current));
  const columns: Column<Application>[] = [
    {
      header: "",
      cell: (a) => (
        <input
          type="checkbox"
          aria-label={`Compare ${a.candidateName}`}
          checked={compare.includes(a.id)}
          disabled={!compare.includes(a.id) && compare.length >= 3}
          onClick={(e) => e.stopPropagation()}
          onChange={() => toggle(a.id)}
        />
      ),
      text: () => "",
    },
    {
      header: "Candidate",
      cell: (a) => (
        <span className="flex items-center gap-1.5 font-medium">
          {a.candidateName}
          {best?.id === a.id && <span title="Best match"><Star className="size-3.5 fill-current text-warn" aria-label="Best match" /></span>}
        </span>
      ),
      text: (a) => a.candidateName,
      sort: (a) => a.candidateName,
    },
    { header: "Email", cell: (a) => a.email || "—", optional: true },
    { header: "File", cell: (a) => a.fileName, optional: true },
    { header: "Text", cell: (a) => (a.extractionStatus === "Extracted" ? <Badge tone="ok">Extracted</Badge> : <Badge tone="warn">Unreadable</Badge>), text: (a) => a.extractionStatus },
    { header: "Score", align: "right", mono: true, cell: (a) => (a.score === null ? "—" : a.score), sort: (a) => a.score ?? -1 },
    { header: "Match", cell: (a) => (a.band ? <StatusBadge status={a.band} /> : "—"), text: (a) => a.band ?? "", sort: (a) => a.score ?? -1 },
    { header: "AI similarity", align: "right", cell: (a) => <SimilarityCell match={ai.scores.get(a.id)} />, text: (a) => ai.scores.get(a.id)?.similarity ?? "", sort: (a) => ai.scores.get(a.id)?.similarity ?? -1 },
    {
      header: "Recommendation",
      cell: (a) => (a.recommendation ? <Badge tone={RECOMMENDATION[a.recommendation].tone}>{RECOMMENDATION[a.recommendation].label}</Badge> : "—"),
      text: (a) => (a.recommendation ? RECOMMENDATION[a.recommendation].label : ""),
    },
    { header: "Status", cell: (a) => <StatusBadge status={a.status} />, sort: (a) => a.status },
    { header: "Interview", cell: (a) => (a.interviewStart ? dateTime(a.interviewStart) : "—"), sort: (a) => a.interviewStart ?? "", optional: true },
    { header: "Int. score", align: "right", mono: true, cell: (a) => (a.interviewScore ? `${a.interviewScore}/5` : "—"), sort: (a) => a.interviewScore ?? 0, optional: true },
    { header: "Uploaded", cell: (a) => dateTime(a.createdAt), mono: true, sort: (a) => a.createdAt, optional: true },
  ];

  return (
    <>
      <PageHeader
        back={<Link to="/recruitment" className="mb-2 inline-flex items-center gap-1 text-xs text-muted-foreground hover:text-foreground print:hidden"><ArrowLeft className="size-3.5" />Recruitment</Link>}
        title={<span className="flex items-center gap-2.5">{posting.title}<StatusBadge status={posting.status} /></span>}
        description="Scores come from the posting's weighted keywords. Elimination candidates are only flagged; HR makes every decision."
        actions={
          <>
            <Button variant="outline" onClick={() => setEditing(true)}><Pencil />Edit</Button>
            <Button variant="outline" disabled={ai.busy || applications.length === 0} title="Separate AI similarity column; the rule score does not change" onClick={() => void ai.run()}>
              {ai.busy ? "Matching…" : "AI match"}
            </Button>
            <Button variant="outline" disabled={applications.length === 0} onClick={() => attempt(() => command(`/v1/job-postings/${posting.id}/screen`, { expectedVersion: posting.version }).then(load), "All CVs rescreened.")}>Rescreen all</Button>
            <Button disabled={posting.status !== "Open"} title={posting.status !== "Open" ? "Open the posting to add CVs" : undefined} onClick={() => picker.current?.click()}><FileUp />Upload CVs</Button>
            <input
              ref={picker}
              type="file"
              multiple
              hidden
              accept=".pdf,.docx,.txt"
              onChange={(e) => {
                const chosen = [...(e.target.files ?? [])];
                e.target.value = "";
                if (chosen.length) setFiles(chosen);
              }}
            />
          </>
        }
      />
      <StatGrid>
        <Stat label="Applications" value={applications.length} hint={`${applications.filter((a) => !decided(a)).length} open`} />
        <Stat label="Strong matches" value={applications.filter((a) => a.band === "Strong").length} hint="Score 75 or more" />
        <Stat label="Elimination candidates" value={eliminate.length} hint="No match or a required keyword missing" tone={eliminate.length ? "warn" : undefined} />
        <Stat label="Best match" value={best ? best.candidateName : "—"} hint={best ? `Score ${best.score}` : undefined} />
      </StatGrid>
      <div className="space-y-4">
        <Card>
          <DefinitionList
            items={[
              ["Minimum score", <span className="num">{posting.minScore}</span>],
              ["Applications", <span className="num">{applications.length}</span>],
              ["Created", dateTime(posting.createdAt)],
              ["Required keywords", posting.keywords.filter((k) => k.required).map((k) => k.keyword).join(", ") || "—"],
            ]}
          />
          {posting.description && <p className="border-t px-4 py-3 text-[13px] whitespace-pre-wrap text-muted-foreground">{posting.description}</p>}
        </Card>
        <Card>
          <CardHeader title="Keywords" description="Weight 1–5; synonyms count as the same keyword." />
          <ul className="flex flex-wrap gap-2 p-4">
            {posting.keywords.map((k) => (
              <li key={k.keyword} className="rounded-md border px-2.5 py-1.5 text-[13px]" title={k.synonyms.length ? `Synonyms: ${k.synonyms.join(", ")}` : undefined}>
                <span className="font-medium">{k.keyword}</span>
                <span className="ml-1.5 text-xs text-muted-foreground">×{k.weight}</span>
                {k.required && <Badge tone="warn">required</Badge>}
              </li>
            ))}
          </ul>
          <KeywordSuggestions posting={posting} onApplied={() => { load(); ai.reload(); }} />
        </Card>
        <Card>
          <DataTable
            caption="Applications"
            columns={columns}
            rows={rows}
            rowKey={(a) => a.id}
            onRowClick={setViewing}
            search={(a) => `${a.candidateName} ${a.email ?? ""} ${a.fileName}`}
            searchPlaceholder="Search candidates"
            emptyTitle="No CVs uploaded yet"
            toolbar={
              <>
                <Select aria-label="Filter" className="w-52" value={filter} onChange={(e) => setFilter(e.target.value)}>
                  <option value="">All applications</option>
                  <option value="Open">Not decided</option>
                  <option value="EliminationCandidate">Elimination candidates</option>
                  <option value="ManualReview">Manual review</option>
                  <option value="Shortlisted">Shortlisted</option>
                  <option value="Interview">Interview</option>
                  <option value="Rejected">Rejected</option>
                </Select>
                <Button size="sm" variant="outline" disabled={compare.length < 2} onClick={() => setComparing(true)}>Compare ({compare.length}/3)</Button>
                {eliminate.length > 0 && <Button size="sm" variant="outline" onClick={() => setBulkRejecting(true)}>Reject {eliminate.length} elimination candidate{eliminate.length === 1 ? "" : "s"}…</Button>}
              </>
            }
          />
        </Card>
      </div>
      {editing && <PostingDialog existing={posting} onClose={() => setEditing(false)} onSaved={load} />}
      {files && <UploadDialog posting={posting} files={files} onClose={() => setFiles(null)} onDone={load} />}
      {viewing && <ApplicationModal application={viewing} onClose={() => setViewing(null)} onDecided={load} />}
      {comparing && <CompareDialog posting={posting} applications={applications.filter((a) => compare.includes(a.id))} onClose={() => setComparing(false)} />}
      {bulkRejecting && <BulkRejectDialog posting={posting} candidates={eliminate} onClose={() => setBulkRejecting(false)} onDone={load} />}
    </>
  );
}

/** Side-by-side view of two or three candidates for the same posting: score, matched and missing keywords. */
function CompareDialog({ posting, applications, onClose }: { posting: { keywords: { keyword: string; weight: number; required: boolean }[] }; applications: Application[]; onClose: () => void }) {
  const [screenings, setScreenings] = useState<Record<string, Screening | null>>({});
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    Promise.all(applications.map((a) => api.get<{ screening: Screening | null }>(`/v1/applications/${a.id}`).then((d) => [a.id, d.screening] as const)))
      .then((pairs) => setScreenings(Object.fromEntries(pairs)), (err) => setError(message(err)));
  }, [applications]);
  const matched = (id: string, keyword: string) => screenings[id]?.matched.some((m) => m.keyword === keyword);
  return (
    <Modal open wide onClose={onClose} title="Compare candidates" description="Keyword evidence from each CV. The comparison does not decide; HR records every decision on the candidate.">
      {error && <ErrorNote>{error}</ErrorNote>}
      <div className="overflow-x-auto">
        <table className="w-full text-[13px]">
          <caption className="sr-only">Candidate comparison</caption>
          <thead>
            <tr className="border-b text-left text-xs text-muted-foreground">
              <th className="py-1.5 pr-3 font-medium">Keyword</th>
              {applications.map((a) => <th key={a.id} className="px-3 py-1.5 font-medium text-foreground">{a.candidateName}</th>)}
            </tr>
          </thead>
          <tbody>
            <tr className="border-b"><th className="py-1.5 pr-3 text-left font-normal text-muted-foreground">Score</th>{applications.map((a) => <td key={a.id} className="num px-3 py-1.5 text-base font-semibold">{a.score ?? "—"}</td>)}</tr>
            <tr className="border-b"><th className="py-1.5 pr-3 text-left font-normal text-muted-foreground">Status</th>{applications.map((a) => <td key={a.id} className="px-3 py-1.5"><StatusBadge status={a.status} /></td>)}</tr>
            <tr className="border-b"><th className="py-1.5 pr-3 text-left font-normal text-muted-foreground">Interview</th>{applications.map((a) => <td key={a.id} className="px-3 py-1.5">{a.interviewStart ? dateTime(a.interviewStart) : "—"}</td>)}</tr>
            {posting.keywords.map((k) => (
              <tr key={k.keyword} className="border-b last:border-b-0">
                <th className="py-1.5 pr-3 text-left font-normal">{k.keyword}<span className="ml-1 text-xs text-muted-foreground">×{k.weight}</span>{k.required && <span className="ml-1 text-xs text-warn">required</span>}</th>
                {applications.map((a) => (
                  <td key={a.id} className="px-3 py-1.5">
                    {screenings[a.id] === undefined ? "…" : matched(a.id, k.keyword) ? <Check className="size-4 text-ok" aria-label="Found" /> : <X className={k.required ? "size-4 text-bad" : "size-4 text-muted-foreground"} aria-label="Not found" />}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Modal>
  );
}
