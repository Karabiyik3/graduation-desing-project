import { useCallback, useEffect, useRef, useState } from "react";
import { FileText, Loader2, Paperclip, Sparkles, Upload } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { Badge, ErrorNote, toast } from "@/components/ui/kit";
import { api, apiBlob } from "@/lib/api";
import { dateTime, money, qty } from "@/lib/format";

/* B15 (live mode): document attachments kept in PostgreSQL and AI purchase-draft proposals read from a supplier document. */

export interface Attachment { id: string; ownerType: string; ownerId: string; fileName: string; contentType: string; fileSize: number; extractionStatus: string; createdAt: string }
interface ExtractedLine { productCode: string | null; productName: string | null; quantity: number | null; unitPrice: number | null; taxRate: number | null; problem: string | null }
interface DocumentProposal { proposal: { id: string } | null; attachment: Attachment | null; documentNumber: string | null; supplierText: string | null; supplierCode: string | null; lines: ExtractedLine[]; warnings: string[]; modelId: string }

const MAX_BYTES = 2 * 1024 * 1024;
const errorText = (error: unknown) => (error instanceof Error ? error.message : "The action could not be completed.");

function toBase64(file: File) {
  return new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(",")[1] ?? "");
    reader.onerror = () => reject(new Error("The file could not be read."));
    reader.readAsDataURL(file);
  });
}

/** Opens a stored file through an authenticated request (a plain link would not carry the bearer token). */
export async function openAttachment(attachment: Attachment) {
  try {
    const url = URL.createObjectURL(await apiBlob(`/v1/attachments/${attachment.id}/file`));
    window.open(url, "_blank", "noopener");
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  } catch (error) {
    toast(errorText(error), "error");
  }
}

/** Source documents of the caller's own AI proposals, keyed by proposal id. */
export function useProposalAttachments(reloadKey: number) {
  const [byProposal, setByProposal] = useState<Map<string, Attachment>>(new Map());
  useEffect(() => {
    api.get<Attachment[]>("/v1/attachments?ownerType=AiProposal").then((rows) => setByProposal(new Map(rows.map((a) => [a.ownerId, a]))), () => undefined);
  }, [reloadKey]);
  return byProposal;
}

export function DocumentProposalCard({ onProposal }: { onProposal: () => void }) {
  const picker = useRef<HTMLInputElement>(null);
  const [state, setState] = useState<{ busy: boolean; result?: DocumentProposal; error?: string; fileName?: string }>({ busy: false });
  const read = async (file: File) => {
    if (file.size > MAX_BYTES) return setState({ busy: false, error: "The file must be 2 MB or smaller." });
    setState({ busy: true, fileName: file.name });
    try {
      const result = await api.post<DocumentProposal>("/v1/ai/document-proposals", { fileName: file.name, contentBase64: await toBase64(file) });
      setState({ busy: false, result, fileName: file.name });
      if (result.proposal) onProposal();
    } catch (error) {
      setState({ busy: false, error: errorText(error), fileName: file.name });
    }
  };
  const r = state.result;
  return (
    <Card>
      <CardHeader
        title={<span className="flex items-center gap-1.5"><Sparkles className="size-4" aria-hidden />Purchase draft from a document</span>}
        description="Upload a synthetic supplier invoice, delivery note or quote (PDF, DOCX or TXT). AI reads it; nothing is recorded until you confirm the proposal."
      />
      <div className="space-y-3 p-4 text-[12.5px]">
        <input ref={picker} type="file" hidden accept=".pdf,.docx,.txt" onChange={(e) => { const file = e.target.files?.[0]; e.target.value = ""; if (file) void read(file); }} />
        <Button size="sm" variant="ghost" disabled={state.busy} onClick={() => picker.current?.click()}>
          {state.busy ? <Loader2 className="animate-spin" /> : <Upload />}{state.busy ? `Reading ${state.fileName}…` : "Choose document"}
        </Button>
        {state.error && <ErrorNote>{state.error}</ErrorNote>}
        {r && (
          <div className="space-y-2">
            <div className="flex flex-wrap items-center gap-2">
              {r.proposal ? <Badge tone="ok">Proposal created</Badge> : <Badge tone="warn">No proposal</Badge>}
              <span className="text-muted-foreground">{state.fileName}{r.documentNumber ? ` · ${r.documentNumber}` : ""} · {r.modelId}</span>
            </div>
            <p>Supplier: <span className="font-medium">{r.supplierCode ?? "not matched"}</span>{r.supplierText ? ` (document: ${r.supplierText})` : ""}</p>
            {r.lines.length > 0 && (
              <ul className="space-y-1">
                {r.lines.map((l, i) => (
                  <li key={i} className={l.problem ? "text-bad" : ""}>
                    {l.productCode ?? l.productName ?? "?"} · {l.quantity === null ? "?" : qty(l.quantity)} × {l.unitPrice === null ? "?" : money(l.unitPrice)}
                    {l.taxRate !== null && ` · tax ${Math.round(l.taxRate * 100)}%`}{l.problem && ` — skipped: ${l.problem}`}
                  </li>
                ))}
              </ul>
            )}
            {r.warnings.map((w) => <p key={w} className="text-warn">{w}</p>)}
            {r.proposal && <p className="text-muted-foreground">Review it in AI proposals below; the source document is attached to the proposal.</p>}
          </div>
        )}
      </div>
    </Card>
  );
}

/** Documents of a purchase order or invoice; a confirmed AI proposal's source document is listed with its order. */
export function AttachmentsCard({ ownerType, ownerId, canUpload }: { ownerType: "PurchaseOrder" | "Invoice"; ownerId: string; canUpload: boolean }) {
  const picker = useRef<HTMLInputElement>(null);
  const [rows, setRows] = useState<Attachment[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const load = useCallback(() => {
    api.get<Attachment[]>(`/v1/attachments?ownerType=${ownerType}&ownerId=${ownerId}`).then((r) => { setRows(r); setError(null); }, (e) => setError(errorText(e)));
  }, [ownerType, ownerId]);
  useEffect(load, [load]);
  const upload = async (file: File) => {
    if (file.size > MAX_BYTES) return toast("The file must be 2 MB or smaller.", "error");
    setBusy(true);
    try {
      await api.post("/v1/attachments", { requestId: crypto.randomUUID(), data: { ownerType, ownerId, fileName: file.name, contentBase64: await toBase64(file) } });
      toast("Document attached.");
      load();
    } catch (e) {
      toast(errorText(e), "error");
    } finally {
      setBusy(false);
    }
  };
  return (
    <Card>
      <CardHeader
        title={<span className="flex items-center gap-1.5"><Paperclip className="size-4" aria-hidden />Documents</span>}
        description="Stored with the record; files cannot be edited or deleted."
        action={canUpload && (
          <>
            <input ref={picker} type="file" hidden accept=".pdf,.docx,.txt" onChange={(e) => { const file = e.target.files?.[0]; e.target.value = ""; if (file) void upload(file); }} />
            <Button size="sm" variant="ghost" disabled={busy} onClick={() => picker.current?.click()}>{busy ? <Loader2 className="animate-spin" /> : <Upload />}Attach</Button>
          </>
        )}
      />
      <div className="p-4 text-[12.5px]">
        {error && <ErrorNote>{error}</ErrorNote>}
        {rows?.length === 0 && <p className="text-muted-foreground">No documents.</p>}
        <ul className="space-y-1.5">
          {rows?.map((a) => (
            <li key={a.id} className="flex items-center justify-between gap-2">
              <button type="button" className="flex items-center gap-1.5 text-left hover:underline" onClick={() => void openAttachment(a)}>
                <FileText className="size-3.5 shrink-0" aria-hidden />{a.fileName}
              </button>
              <span className="text-muted-foreground">{a.ownerType === "AiProposal" ? "from AI proposal · " : ""}{Math.ceil(a.fileSize / 1024)} KB · {dateTime(a.createdAt)}</span>
            </li>
          ))}
        </ul>
      </div>
    </Card>
  );
}
