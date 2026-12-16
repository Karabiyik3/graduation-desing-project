import { useCallback, useEffect, useRef, useState } from "react";
import { Download, Paperclip, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { EmptyState, attempt, toast } from "@/components/ui/kit";
import { guidOf } from "@/data/live";
import { addAttachment, removeAttachment, useDb } from "@/data/store";
import type { Attachment } from "@/data/types";
import { api, apiBlob } from "@/lib/api";
import { date } from "@/lib/format";
import { LIVE } from "@/lib/mode";

const MAX_BYTES = 2 * 1024 * 1024;
const ACCEPT = ".pdf,.png,.jpg,.jpeg,.txt,.csv,.docx,.xlsx";
const LIVE_KIND: Record<Attachment["targetType"], string> = { Invoice: "invoice", Order: "order", Employee: "employee" };

interface AttachmentDto { id: string; fileName: string; fileSize: number; createdAt: string; version: number }
type Row = Attachment & { version?: number; guid?: string };

const readDataUrl = (file: File) =>
  new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result));
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(file);
  });

/** Files kept with an invoice, order or employee record (PDF, image, text or Office, at most 2 MB). */
export function AttachmentsPanel({ targetType, targetId, canEdit }: { targetType: Attachment["targetType"]; targetId: string; canEdit: boolean }) {
  const db = useDb();
  const picker = useRef<HTMLInputElement>(null);
  const [liveRows, setLiveRows] = useState<Row[]>([]);

  const load = useCallback(() => {
    if (!LIVE) return;
    let guid: string;
    try {
      guid = guidOf(LIVE_KIND[targetType], targetId);
    } catch {
      return;
    }
    api.get<AttachmentDto[]>(`/v1/attachments?targetType=${targetType}&targetId=${guid}`).then(
      (rows) => setLiveRows(rows.map((r) => ({ id: r.id, guid: r.id, targetType, targetId, fileName: r.fileName, size: r.fileSize, date: r.createdAt.slice(0, 10), version: r.version }))),
      () => setLiveRows([]),
    );
  }, [targetType, targetId]);
  useEffect(load, [load]);

  const rows: Row[] = LIVE ? liveRows : db.attachments.filter((a) => a.targetType === targetType && a.targetId === targetId);

  async function upload(file: File) {
    if (file.size > MAX_BYTES) return toast("Files must be at most 2 MB.", "error");
    const dataUrl = await readDataUrl(file);
    attempt(async () => {
      if (!LIVE) return addAttachment(targetType, targetId, { name: file.name, size: file.size, dataUrl });
      await api.post("/v1/attachments", {
        requestId: crypto.randomUUID(),
        data: { targetType, targetId: guidOf(LIVE_KIND[targetType], targetId), fileName: file.name, contentBase64: dataUrl.slice(dataUrl.indexOf(",") + 1) },
      });
      load();
    }, "File attached.");
  }

  async function download(row: Row) {
    try {
      const url = LIVE ? URL.createObjectURL(await apiBlob(`/v1/attachments/${row.guid}/file`)) : row.dataUrl!;
      Object.assign(document.createElement("a"), { href: url, download: row.fileName }).click();
      if (LIVE) URL.revokeObjectURL(url);
    } catch (error) {
      toast(error instanceof Error ? error.message : "The file could not be downloaded.", "error");
    }
  }

  const remove = (row: Row) =>
    attempt(async () => {
      if (!LIVE) return removeAttachment(row.id);
      await api.post(`/v1/attachments/${row.guid}/remove`, { requestId: crypto.randomUUID(), data: { expectedVersion: row.version ?? 1 } });
      load();
    }, "File removed.");

  return (
    <Card>
      <CardHeader
        title="Files"
        action={
          canEdit && (
            <>
              <Button size="sm" variant="outline" onClick={() => picker.current?.click()}><Paperclip />Attach file</Button>
              <input
                ref={picker}
                type="file"
                hidden
                accept={ACCEPT}
                onChange={(e) => {
                  const file = e.target.files?.[0];
                  e.target.value = "";
                  if (file) void upload(file);
                }}
              />
            </>
          )
        }
      />
      {rows.length === 0 ? (
        <EmptyState title="No files" />
      ) : (
        <ul>
          {rows.map((row) => (
            <li key={row.id} className="flex items-center gap-2 border-b px-4 py-2 text-[13px] last:border-b-0">
              <span className="min-w-0 flex-1 truncate font-medium">{row.fileName}</span>
              <span className="text-xs text-muted-foreground">{Math.ceil(row.size / 1024)} KB · {date(row.date)}</span>
              <Button size="icon" variant="ghost" className="size-7" aria-label={`Download ${row.fileName}`} onClick={() => void download(row)}><Download /></Button>
              {canEdit && <Button size="icon" variant="ghost" className="size-7" aria-label={`Remove ${row.fileName}`} onClick={() => remove(row)}><Trash2 /></Button>}
            </li>
          ))}
        </ul>
      )}
    </Card>
  );
}
