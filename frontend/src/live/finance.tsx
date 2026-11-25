import { useState } from "react";
import { Button } from "@/components/ui/button";
import { CommandForm, Field, Issue, num, Records, Rows, useRead, val, type Row } from "./shared";

type InvoiceSource = {
    order: {
        order: { id: string; number: string; kind: string; partnerId: string; version: number };
        lines: {
            id: string;
            productId: string;
            quantity: number;
            fulfilled: number;
            unitPrice: number;
            demoTaxRate: number;
        }[];
    };
    receipts: { id: string; lines: { orderLineId: string; quantity: number }[] }[];
    invoiced: { productId: string; receiptId: string | null; quantity: number }[];
};
function SourceForm({ source, receiptId }: { source: InvoiceSource; receiptId: string | null }) {
    const { order, lines } = source.order;
    const receipt = source.receipts.find((r) => r.id === receiptId);
    const available = lines
        .map((l) => {
            const received = receipt?.lines.find((r) => r.orderLineId === l.id)?.quantity ?? 0;
            const invoiced =
                source.invoiced.find((r) => r.productId === l.productId && r.receiptId === receiptId)?.quantity ?? 0;
            return { ...l, remaining: (receiptId ? received : l.fulfilled) - invoiced };
        })
        .filter((l) => l.remaining > 0);
    if (!available.length) return <p className="text-sm">Bu kaynakta faturalanabilecek miktar yok.</p>;
    return (
        <CommandForm
            title={order.number + " · Fatura oluştur"}
            command={(f) => ({
                path: "/invoices",
                data: {
                    number: val(f, "number"),
                    kind: order.kind === "Sales" ? "Sale" : "Purchase",
                    partnerId: order.partnerId,
                    orderId: order.id,
                    receiptId,
                    expectedSourceVersion: order.version,
                    lines: available
                        .map((l) => ({
                            productId: l.productId,
                            quantity: num(f, l.id),
                            unitPrice: l.unitPrice,
                            demoTaxRate: l.demoTaxRate,
                        }))
                        .filter((l) => l.quantity > 0),
                },
            })}
        >
            <Field name="number" label="Fatura numarası" />
            {available.map((l) => (
                <Field
                    key={l.id}
                    name={l.id}
                    label={l.productId + " · Miktar"}
                    type="number"
                    initial={l.remaining}
                    min={0}
                    max={l.remaining}
                    step="any"
                />
            ))}
        </CommandForm>
    );
}
export function Invoices() {
    const [id, setId] = useState(""),
        [invoice, setInvoice] = useState("");
    const q = useRead<InvoiceSource>("/finance/sources/" + id, !!id);
    const detail = useRead<{ lines: Row[] }>("/invoices/" + invoice, !!invoice);
    return (
        <>
            <Records
                title="Faturalar"
                path="/invoices"
                columns={["number", "kind", "total", "outstanding", "status"]}
                action={(r) => (
                    <Button variant="outline" onClick={() => setInvoice(String(r.id))}>
                        Satırlar
                    </Button>
                )}
            />
            {detail.error && <Issue error={detail.error} />}
            {detail.data && (
                <Rows rows={detail.data.lines} columns={["productId", "quantity", "unitPrice", "net", "tax"]} />
            )}
            <Records
                title="Fatura kaynakları"
                path="/finance/sources"
                columns={["number", "kind", "status"]}
                action={(r) => (
                    <Button variant="outline" onClick={() => setId(String(r.id))}>
                        Kaynağı aç
                    </Button>
                )}
            />
            {q.error && <Issue error={q.error} />}
            {q.data &&
                (q.data.order.order.kind === "Sales" ? (
                    <SourceForm key={id} source={q.data} receiptId={null} />
                ) : q.data.receipts.length ? (
                    q.data.receipts.map((r, i) => (
                        <section className="space-y-2" key={r.id}>
                            <h3>
                                Mal kabulü {i + 1} · {r.id}
                            </h3>
                            <SourceForm source={q.data!} receiptId={r.id} />
                        </section>
                    ))
                ) : (
                    <p>Bu sipariş için mal kabulü bekleniyor.</p>
                ))}
        </>
    );
}
type Account = { id: string; code: string; name: string; kind: string };
export function Payments() {
    const [invoice, setInvoice] = useState<Row | null>(null);
    const accounts = useRead<Account[]>("/accounts");
    const year = new Date().getFullYear();
    return (
        <>
            <Records
                title="Ödeme ve tahsilatlar"
                path={`/finance/reports?kind=CashMovements&from=${year}-01-01T00:00:00Z&to=${year + 1}-01-01T00:00:00Z`}
                columns={["createdAt", "partnerId", "amount"]}
            />
            <Records
                title="Fatura ödemesi"
                path="/invoices"
                columns={["number", "kind", "outstanding"]}
                action={(r) =>
                    Number(r.outstanding) > 0 && (
                        <Button variant="outline" onClick={() => setInvoice(r)}>
                            Ödeme gir
                        </Button>
                    )
                }
            />
            {accounts.error && <Issue error={accounts.error} />}
            {invoice && (
                <CommandForm
                    key={String(invoice.id)}
                    title={invoice.number + " · Ödeme"}
                    onSaved={() => setInvoice(null)}
                    command={(f) => ({
                        path: "/payments",
                        data: {
                            partnerId: invoice.partnerId,
                            cashAccountId: val(f, "cash"),
                            amount: num(f, "amount"),
                            allocations: [{ invoiceId: invoice.id, amount: num(f, "amount") }],
                        },
                    })}
                >
                    <Field
                        label="Kasa / banka"
                        name="cash"
                        options={(accounts.data ?? [])
                            .filter((a) => a.kind === "Cash")
                            .map((a) => ({ value: a.id, label: a.code + " · " + a.name }))}
                    />
                    <Field
                        label="Tutar"
                        name="amount"
                        type="number"
                        step="0.01"
                        min={0.01}
                        initial={Number(invoice.outstanding)}
                        max={Number(invoice.outstanding)}
                    />
                </CommandForm>
            )}
        </>
    );
}
export function Journals() {
    const [id, setId] = useState("");
    const detail = useRead<{ lines: Row[] }>("/journals/" + id, !!id);
    const accounts = useRead<Account[]>("/accounts");
    const options = (accounts.data ?? []).map((a) => ({ value: a.id, label: a.code + " · " + a.name }));
    return (
        <>
            <Records
                title="Muhasebe fişleri"
                path="/journals"
                columns={["reference", "sourceType", "postedAt", "debit", "credit"]}
                action={(r) => (
                    <Button variant="outline" onClick={() => setId(String(r.id))}>
                        Fişi aç
                    </Button>
                )}
            />
            {(accounts.error || detail.error) && <Issue error={(accounts.error || detail.error)!} />}
            {detail.data && (
                <Rows rows={detail.data.lines} columns={["accountCode", "accountName", "debit", "credit"]} />
            )}
            <CommandForm
                title="Manuel fiş"
                command={(f) => ({
                    path: "/journals",
                    data: {
                        reference: val(f, "reference"),
                        reason: val(f, "reason"),
                        lines: [
                            { accountId: val(f, "debit"), debit: num(f, "amount"), credit: 0 },
                            { accountId: val(f, "credit"), debit: 0, credit: num(f, "amount") },
                        ],
                    },
                })}
            >
                <Field name="reference" label="Referans" />
                <Field name="reason" label="Açıklama" />
                <Field name="amount" label="Tutar" type="number" step="0.01" min={0.01} />
                <Field name="debit" label="Borç hesabı" options={options} />
                <Field name="credit" label="Alacak hesabı" options={options} />
            </CommandForm>
        </>
    );
}
