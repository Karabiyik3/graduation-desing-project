import { useRef, useState, type FormEvent, type ReactNode } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/ui/button";
import { ErrorNote } from "@/components/ui/kit";
import { api, ApiError } from "@/lib/api";
import type { PageResult } from "@/types";

export interface Profile {
    displayName: string;
    permissions: string[];
    roles: string[];
    employeeId: string | null;
}
export interface Option {
    id: string;
    code: string;
    name: string;
    active: boolean;
    kind?: string;
}
export type Cell = string | number | boolean | null;
export type Row = Record<string, Cell>;
export type Choices = { value: string; label: string }[];
export const inputStyle = "h-9 w-full min-w-0 rounded-md border border-input bg-background px-2 text-sm";
export const allowed = (person: Profile, ...permissions: string[]) =>
    permissions.some((p) => person.permissions.includes(p));

function pageUrl(path: string, page: number, size: number) {
    return `${path}${path.includes("?") ? "&" : "?"}page=${page}&pageSize=${size}`;
}
export function useRead<T>(path: string, enabled = true) {
    return useQuery({ queryKey: ["read", path], queryFn: () => api.get<T>("/v1" + path), enabled });
}
export function useOptions(path: string, enabled = true) {
    return useQuery({
        queryKey: ["options", path],
        enabled,
        queryFn: async () => {
            const result: Option[] = [];
            let page = 1;
            for (;;) {
                const data = await api.get<PageResult<Option>>("/v1" + pageUrl(path, page++, 100));
                result.push(...data.items);
                if (result.length >= data.totalCount || !data.items.length) return result;
            }
        },
    });
}
export function choices(options: Option[] | undefined, kind?: string): Choices {
    return (options ?? [])
        .filter((o) => o.active && (!kind || o.kind === kind))
        .map((o) => ({ value: o.id, label: o.code + " · " + o.name }));
}
export function Issue({ error }: { error: Error }) {
    const prefix = error instanceof ApiError ? `ERP (${error.status}) · ` : "";
    return (
        <ErrorNote>
            {prefix}
            {error.message}
        </ErrorNote>
    );
}

const captions: Record<string, string> = {
    code: "Kod",
    name: "Ad",
    unit: "Birim",
    active: "Etkin",
    reorderLevel: "Sipariş eşiği",
    number: "Numara",
    status: "Durum",
    kind: "Tür",
    net: "Net",
    tax: "Vergi",
    quantity: "Miktar",
    inventoryValue: "Stok değeri",
    averageCost: "Ort. maliyet",
    productId: "Ürün",
    warehouseId: "Depo",
    createdAt: "Tarih",
    signedQuantity: "Miktar değişimi",
    signedValue: "Değer değişimi",
    total: "Toplam",
    outstanding: "Kalan",
    reference: "Referans",
    sourceType: "Kaynak",
    postedAt: "Kayıt tarihi",
    debit: "Borç",
    credit: "Alacak",
    recipeVersion: "Reçete sürümü",
    laborPerUnit: "Birim işçilik",
    overheadPerUnit: "Birim genel gider",
    planned: "Planlanan",
    accepted: "Kabul",
    rejected: "Fire",
    totalCost: "Maliyet",
    startDate: "Başlangıç",
    endDate: "Bitiş",
    category: "İzin türü",
    workingDays: "İş günü",
    displayName: "Görünen ad",
    demoBaseSalary: "Örnek temel ücret",
    leaveAllowance: "İzin hakkı",
    carrier: "Enerji türü",
    fromUnit: "Kaynak birim",
    toUnit: "Hedef birim",
    factor: "Katsayı",
    source: "Kaynak",
    occurredAt: "Zaman",
    operation: "İşlem",
    outcome: "Sonuç",
    employeeId: "Çalışan",
    reason: "Açıklama",
    required: "İhtiyaç",
    available: "Mevcut",
    shortage: "Eksik miktar",
    plannedCost: "Tahmini maliyet",
    period: "Dönem",
    revision: "Revizyon",
    gross: "Brüt",
    knownSources: "Bilinen kaynak",
    unknownSources: "Bilinmeyen kaynak",
    accountCode: "Hesap kodu",
    accountName: "Hesap adı",
    fulfilled: "Karşılanan",
    unitPrice: "Birim fiyat",
    amount: "Tutar",
    partnerId: "İş ortağı",
    validFrom: "Geçerlilik başlangıcı",
    id: "Kayıt kimliği",
    version: "Sürüm",
};
const values: Record<string, string> = {
    Draft: "Taslak",
    PendingApproval: "Onay bekliyor",
    Approved: "Onaylandı",
    Rejected: "Reddedildi",
    Fulfilled: "Tamamlandı",
    Confirmed: "Kesinleşti",
    Pending: "Bekliyor",
    Sales: "Satış",
    Purchase: "Satın alma",
    Supplier: "Tedarikçi",
    Customer: "Müşteri",
};
export function show(value: Cell | undefined): string {
    if (value == null) return "—";
    if (typeof value === "boolean") return value ? "Evet" : "Hayır";
    if (typeof value === "number") return value.toLocaleString("tr-TR", { maximumFractionDigits: 6 });
    return values[value] ?? value;
}
type TableProps = { columns: string[]; cell?: (key: string, row: Row) => ReactNode; action?: (row: Row) => ReactNode };
export function Rows({ rows, columns, cell, action }: TableProps & { rows: Row[] }) {
    if (!rows.length) return <p className="p-4 text-sm text-muted-foreground">Kayıt bulunamadı.</p>;
    return (
        <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
                <thead>
                    <tr className="border-b bg-muted">
                        {columns.map((k) => (
                            <th key={k} className="px-3 py-2 font-medium">
                                {captions[k] ?? k}
                            </th>
                        ))}
                        {action && <th>İşlem</th>}
                    </tr>
                </thead>
                <tbody>
                    {rows.map((row, i) => (
                        <tr key={String(row.id ?? i)} className="border-b last:border-0">
                            {columns.map((k) => (
                                <td key={k} className="px-3 py-2">
                                    {cell?.(k, row) ?? show(row[k])}
                                </td>
                            ))}
                            {action && <td className="p-2">{action(row)}</td>}
                        </tr>
                    ))}
                </tbody>
            </table>
        </div>
    );
}
export function Records({ title, path, ...table }: TableProps & { title: string; path: string }) {
    const [page, setPage] = useState(1);
    const q = useRead<PageResult<Row>>(pageUrl(path, page, 25));
    return (
        <section className="rounded-lg border bg-card">
            <h2 className="border-b px-4 py-3 font-medium">{title}</h2>
            {q.error ? (
                <Issue error={q.error} />
            ) : q.data ? (
                <>
                    <Rows rows={q.data.items} {...table} />
                    {q.data.totalCount > 25 || page > 1 ? (
                        <div className="flex items-center gap-3 border-t p-2 text-sm">
                            <Button variant="outline" disabled={page === 1} onClick={() => setPage(page - 1)}>
                                Önceki
                            </Button>
                            <span>Sayfa {page}</span>
                            <Button
                                variant="outline"
                                disabled={page * 25 >= q.data.totalCount}
                                onClick={() => setPage(page + 1)}
                            >
                                Sonraki
                            </Button>
                        </div>
                    ) : null}
                </>
            ) : (
                <p className="p-4">Yükleniyor…</p>
            )}
        </section>
    );
}
export function Field({
    label,
    name,
    type = "text",
    options,
    min,
    max,
    step,
    initial,
    required = true,
}: {
    label: string;
    name: string;
    type?: string;
    options?: Choices;
    min?: number;
    max?: number;
    step?: string;
    initial?: string | number;
    required?: boolean;
}) {
    return (
        <label className="grid gap-1 text-sm">
            {label}
            {options ? (
                <select
                    aria-label={label}
                    className={inputStyle}
                    name={name}
                    required={required}
                    defaultValue={initial ?? ""}
                >
                    <option value="">Seçin</option>
                    {options.map((o) => (
                        <option key={o.value} value={o.value}>
                            {o.label}
                        </option>
                    ))}
                </select>
            ) : (
                <input
                    className={inputStyle}
                    name={name}
                    type={type}
                    required={required}
                    defaultValue={initial}
                    min={min}
                    max={max}
                    step={step}
                />
            )}
        </label>
    );
}
export const val = (f: FormData, key: string) => String(f.get(key) ?? "").trim();
export const num = (f: FormData, key: string) => Number(val(f, key));
type Write = { path: string; data: unknown; method?: "put" | "post" };
export function CommandForm({
    title,
    button = "Kaydet",
    command,
    children,
    onSaved,
}: {
    title: string;
    button?: string;
    command: (f: FormData) => Write;
    children?: ReactNode;
    onSaved?: () => void;
}) {
    const cache = useQueryClient();
    const pending = useRef(false);
    const last = useRef<{ signature: string; requestId: string } | null>(null);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState<Error | null>(null);
    const [message, setMessage] = useState("");
    async function submit(event: FormEvent<HTMLFormElement>) {
        event.preventDefault();
        if (pending.current) return;
        const form = event.currentTarget;
        const fields = new FormData(form);
        pending.current = true;
        setBusy(true);
        setError(null);
        setMessage("");
        try {
            const { path, data, method = "post" } = command(fields);
            const signature = JSON.stringify([method, path, data]);
            if (last.current?.signature !== signature) last.current = { signature, requestId: crypto.randomUUID() };
            await api[method]("/v1" + path, { data, requestId: last.current.requestId });
            last.current = null;
            form.reset();
            setMessage("İşlem kaydedildi.");
            await cache.invalidateQueries();
            onSaved?.();
        } catch (e) {
            setError(e instanceof Error ? e : new Error(String(e)));
            if (e instanceof ApiError && e.status === 409) await cache.invalidateQueries();
        } finally {
            pending.current = false;
            setBusy(false);
        }
    }
    return (
        <form onSubmit={submit} className="rounded-lg border bg-card p-4" aria-label={title}>
            <h2 className="mb-3 font-medium">{title}</h2>
            <fieldset disabled={busy} className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
                {children}
            </fieldset>
            <div className="mt-3 flex items-center gap-3">
                <Button type="submit" disabled={busy}>
                    {busy ? "Kaydediliyor…" : button}
                </Button>
                {message && <span role="status">{message}</span>}
            </div>
            {error && <Issue error={error} />}
        </form>
    );
}
