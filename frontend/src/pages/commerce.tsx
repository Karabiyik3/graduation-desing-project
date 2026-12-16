import { useEffect, useState, type FormEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { ArrowLeft, Check, Plus, Printer, Trash2 } from "lucide-react";
import { NarrativePanel } from "@/components/insights";
import { AttachmentsCard } from "@/components/documents";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { FormDialog, Modal, ModalFooter } from "@/components/ui/dialogs";
import { Input, Select } from "@/components/ui/input";
import { DefinitionList, EmptyState, ErrorNote, PageHeader, StatusBadge, attempt, useSubmit } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import { invoiceOpen, onHand, orderTotal, partnerName, productName, warehouseName } from "@/data/selectors";
import { cancelOrder, confirmQuote, createOrder, today, decidePurchase, fulfilOrder, postInvoice, returnOrder, submitPurchase, useDb } from "@/data/store";
import { apiIdOf } from "@/data/live";
import type { Db, Order, OrderKind, OrderLine } from "@/data/types";
import { cn } from "@/lib/utils";
import { useActor } from "@/hooks/use-auth";
import { api } from "@/lib/api";
import { AttachmentsPanel } from "@/components/attachments";
import { LIVE } from "@/lib/mode";
import { date, dateTime, money, qty } from "@/lib/format";

const COPY = {
  sales: { title: "Sales Orders", one: "Sales order", base: "/sales", partner: "Customer", partnerKind: "Customer", action: "Delivery", doc: "Deliveries", description: "An order does not reduce physical stock; stock decreases on delivery." },
  purchase: { title: "Purchasing", one: "Purchase", base: "/purchasing", partner: "Supplier", partnerKind: "Supplier", action: "Goods receipt", doc: "Goods receipts", description: "Drafts are submitted for approval; goods are received after an authorised decision." },
} as const;

interface DraftLine {
  productId: string;
  qty: string;
  price: string;
  discount: string;
  /** Quantity and price are per purchase unit (for example a box). */
  inPurchaseUnit?: boolean;
}

const CURRENCIES = ["TRY", "USD", "EUR", "GBP"];
const percent = (rate?: number) => (rate ? String(Math.round(rate * 10000) / 100) : "");

function OrderDialog({ kind, open, onClose }: { kind: OrderKind; open: boolean; onClose: () => void }) {
  const db = useDb();
  const navigate = useNavigate();
  const copy = COPY[kind];
  const partners = db.partners.filter((p) => p.kind === copy.partnerKind && p.active);
  const products = db.products.filter((p) => p.active && (kind === "sales" ? p.type !== "Raw Material" : p.type !== "Finished Good"));
  const warehouses = db.warehouses.filter((w) => w.active);
  const [partnerId, setPartnerId] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const [rate, setRate] = useState("");
  const discountOf = (id: string) => (kind === "sales" ? percent(db.partners.find((p) => p.id === id)?.discountRate) : "");
  const blank = (forPartner = partnerId): DraftLine => {
    const product = products[0];
    return { productId: product.id, qty: "1", price: kind === "sales" ? String(product.salePrice) : "", discount: discountOf(forPartner) };
  };
  const [warehouseId, setWarehouseId] = useState("");
  const [note, setNote] = useState("");
  const [quote, setQuote] = useState(false);
  const [validUntil, setValidUntil] = useState("");
  const [lines, setLines] = useState<DraftLine[]>([]);
  const { error, clearError, submit } = useSubmit(onClose);

  useEffect(() => {
    if (!open) return;
    setPartnerId(partners[0]?.id ?? "");
    setCurrency("TRY");
    setRate("");
    const preferred = kind === "sales" ? "DEP-MRK" : "DEP-URT";
    setWarehouseId(db.warehouses.some((w) => w.id === preferred) ? preferred : (db.warehouses.find((w) => w.active)?.id ?? ""));
    setNote("");
    setQuote(false);
    setValidUntil("");
    setLines([blank(partners[0]?.id ?? "")]);
    clearError();
    // The form only resets when the dialog opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  const patch = (index: number, change: Partial<DraftLine>) =>
    setLines((current) => current.map((line, i) => (i === index ? { ...line, ...change } : line)));

  /** Line discount is applied to the unit price before it is sent; the order stores the net unit price. */
  const netPrice = (l: DraftLine) => Math.round(Number(l.price) * (1 - (Number(l.discount) || 0) / 100) * 100) / 100;
  const total = lines.reduce((sum, l) => sum + Number(l.qty) * netPrice(l), 0);
  const foreign = currency !== "TRY";
  const fx = foreign ? Number(rate) || 0 : 1;
  const factorOf = (l: DraftLine) => (l.inPurchaseUnit ? (products.find((p) => p.id === l.productId)?.purchaseFactor ?? 1) : 1);
  /** What the server stores: stock-unit quantity and a TRY unit price. */
  const toStored = (l: DraftLine) => {
    const factor = factorOf(l);
    return { productId: l.productId, qty: Math.round(Number(l.qty) * factor * 10000) / 10000, price: Math.round((netPrice(l) * fx * 100) / factor) / 100, vat: 20 };
  };

  async function changeCurrency(next: string) {
    setCurrency(next);
    setRate("");
    if (next === "TRY" || !LIVE) return;
    try {
      const rates = await api.get<{ rates: { code: string; selling: number | null }[] }>("/v1/exchange-rates");
      const selling = rates.rates.find((r) => r.code === next)?.selling;
      if (selling) setRate(String(selling));
    } catch {
      // The rate stays empty and must be typed in.
    }
  }

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(() => {
      const id = createOrder({
        kind,
        partnerId,
        warehouseId,
        note: note.trim(),
        quote: kind === "sales" && quote,
        validUntil: kind === "sales" && quote && validUntil ? validUntil : undefined,
        currency,
        exchangeRate: foreign ? fx : undefined,
        lines: lines.map(toStored),
      });
      if (typeof id === "string") return navigate(`${copy.base}/${id}`);
      return id.then((created) => navigate(`${copy.base}/${created}`));
    }, kind === "sales" ? (quote ? "Quote created." : "Order created.") : "Draft created.");
  }

  return (
    <Modal open={open} onClose={onClose} wide title={kind === "sales" ? "New sales order" : "New purchase draft"}>
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="grid gap-3 sm:grid-cols-2">
          <div className="space-y-1">
            <Label htmlFor="partner" className="text-xs">{copy.partner}</Label>
            <Select
              id="partner"
              value={partnerId}
              onChange={(e) => {
                setPartnerId(e.target.value);
                if (kind === "sales") setLines((current) => current.map((l) => ({ ...l, discount: discountOf(e.target.value) })));
              }}
            >
              {partners.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
            </Select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="warehouse" className="text-xs">Warehouse</Label>
            <Select id="warehouse" value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
              {warehouses.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
            </Select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="currency" className="text-xs">Currency</Label>
            <Select id="currency" value={currency} onChange={(e) => void changeCurrency(e.target.value)}>
              {CURRENCIES.map((c) => <option key={c}>{c}</option>)}
            </Select>
          </div>
          {foreign && (
            <div className="space-y-1">
              <Label htmlFor="rate" className="text-xs">Rate (1 {currency} = ? TRY)</Label>
              <Input id="rate" type="number" min="0" step="any" required value={rate} onChange={(e) => setRate(e.target.value)} />
            </div>
          )}
        </div>
        <fieldset className="space-y-2">
          <legend className="mb-1 text-xs font-medium">Lines</legend>
          {lines.map((line, index) => (
            <div key={index} className="grid grid-cols-[1fr_64px_88px_64px_32px] items-center gap-1.5">
              <Select
                aria-label="Product"
                value={line.productId}
                onChange={(e) => {
                  const product = products.find((p) => p.id === e.target.value);
                  patch(index, { productId: e.target.value, price: kind === "sales" && !foreign ? String(product?.salePrice ?? "") : line.price, inPurchaseUnit: false });
                }}
              >
                {products.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
              </Select>
              <Input aria-label="Quantity" type="number" min="0" step="any" required value={line.qty} onChange={(e) => patch(index, { qty: e.target.value })} />
              <Input aria-label="Unit price" placeholder="Price" type="number" min="0" step="any" required value={line.price} onChange={(e) => patch(index, { price: e.target.value })} />
              <Input aria-label="Discount %" placeholder="Disc %" type="number" min="0" max="100" step="any" value={line.discount} onChange={(e) => patch(index, { discount: e.target.value })} />
              <Button variant="ghost" size="icon" className="size-8" aria-label="Remove line" disabled={lines.length === 1} onClick={() => setLines(lines.filter((_, i) => i !== index))}>
                <Trash2 />
              </Button>
              {kind === "purchase" && products.find((p) => p.id === line.productId)?.purchaseUnit && (() => {
                const product = products.find((p) => p.id === line.productId)!;
                return (
                  <label className="col-span-5 flex items-center gap-2 text-xs text-muted-foreground">
                    <input type="checkbox" checked={!!line.inPurchaseUnit} onChange={(e) => patch(index, { inPurchaseUnit: e.target.checked })} />
                    Quantity and price per {product.purchaseUnit} (1 {product.purchaseUnit} = {qty(product.purchaseFactor ?? 1)} {product.unit})
                    {line.inPurchaseUnit && <span className="num">→ {qty(toStored(line).qty)} {product.unit}</span>}
                  </label>
                );
              })()}
            </div>
          ))}
          <div className="flex items-center justify-between">
            <Button variant="ghost" size="sm" onClick={() => setLines([...lines, blank()])}><Plus />Add line</Button>
            <span className="text-xs text-muted-foreground">
              Excl. VAT{" "}
              <span className="num text-foreground">{foreign ? `${(total || 0).toFixed(2)} ${currency} ≈ ${money(total * fx || 0)}` : money(total || 0)}</span> · 20% VAT (demo)
            </span>
          </div>
        </fieldset>
        <div className="space-y-1">
          <Label htmlFor="note" className="text-xs">Note</Label>
          <Input id="note" value={note} onChange={(e) => setNote(e.target.value)} />
        </div>
        {kind === "sales" && (
          <label className="flex items-center gap-2 text-[13px]">
            <input type="checkbox" checked={quote} onChange={(e) => setQuote(e.target.checked)} />
            Save as a quote (no stock is reserved until it is converted to an order)
          </label>
        )}
        {kind === "sales" && quote && (
          <div className="space-y-1">
            <Label htmlFor="valid-until" className="text-xs">Valid until (optional)</Label>
            <Input id="valid-until" type="date" className="w-44" min={today()} value={validUntil} onChange={(e) => setValidUntil(e.target.value)} />
          </div>
        )}
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Create" />
      </form>
    </Modal>
  );
}

export function OrdersPage({ kind }: { kind: OrderKind }) {
  const db = useDb();
  const { can } = useActor();
  const navigate = useNavigate();
  const [status, setStatus] = useState("");
  const [creating, setCreating] = useState(false);
  const copy = COPY[kind];
  const all = db.orders.filter((o) => o.kind === kind);
  const statuses = [...new Set(all.map((o) => o.status))];
  const columns: Column<Order>[] = [
    { header: "No", cell: (o) => o.id, mono: true, sort: (o) => o.id },
    { header: copy.partner, cell: (o) => <span className="font-medium">{partnerName(db, o.partnerId)}</span>, sort: (o) => partnerName(db, o.partnerId) },
    { header: "Date", cell: (o) => date(o.date), mono: true, sort: (o) => o.date },
    { header: "Warehouse", cell: (o) => warehouseName(db, o.warehouseId), optional: true },
    { header: "Amount (incl. VAT)", align: "right", mono: true, cell: (o) => money(orderTotal(o).gross), sort: (o) => orderTotal(o).gross },
    { header: "Status", cell: (o) => <StatusBadge status={o.status} />, sort: (o) => o.status },
  ];
  return (
    <>
      <PageHeader
        title={copy.title}
        description={copy.description}
        actions={can(kind === "sales" ? "sales.write" : "purchase.write") && <Button onClick={() => setCreating(true)}><Plus />{kind === "sales" ? "New order" : "New draft"}</Button>}
      />
      <Card>
        <DataTable
          caption={copy.title}
          columns={columns}
          rows={all.filter((o) => !status || o.status === status)}
          rowKey={(o) => o.id}
          onRowClick={(o) => navigate(`${copy.base}/${o.id}`)}
          search={(o) => `${o.id} ${partnerName(db, o.partnerId)}`}
          searchPlaceholder={`Search no. or ${copy.partner.toLocaleLowerCase("en")}`}
          toolbar={
            <Select aria-label="Status" className="w-40" value={status} onChange={(e) => setStatus(e.target.value)}>
              <option value="">All statuses</option>
              {statuses.map((s) => <option key={s}>{s}</option>)}
            </Select>
          }
        />
      </Card>
      {creating && <OrderDialog kind={kind} open onClose={() => setCreating(false)} />}
    </>
  );
}

function FulfilDialog({ order, open, onClose }: { order: Order; open: boolean; onClose: () => void }) {
  const db = useDb();
  const copy = COPY[order.kind];
  const pending = order.lines.filter((l) => l.fulfilled < l.qty);
  const [values, setValues] = useState<Record<string, string>>({});
  const [lots, setLots] = useState<Record<string, string>>({});
  const { error, clearError, submit } = useSubmit(onClose);

  useEffect(() => {
    if (!open) return;
    setValues(Object.fromEntries(pending.map((l) => [l.productId, String(l.qty - l.fulfilled)])));
    setLots({});
    clearError();
    // Quantities reset to the remaining amount only when the dialog opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(
      () => fulfilOrder(order.id, Object.fromEntries(Object.entries(values).map(([key, value]) => [key, Number(value)])), lots),
      `${copy.action} saved. Stock and accounting were updated together.`,
    );
  }

  return (
    <Modal
      open={open}
      onClose={onClose}
      title={`${copy.action} · ${order.id}`}
      description={`Warehouse: ${warehouseName(db, order.warehouseId)}. Stock and accounting entries are written in a single transaction.`}
    >
      <form onSubmit={handleSubmit} className="space-y-3">
        {pending.map((line) => (
          <div key={line.productId} className="grid grid-cols-[1fr_96px_96px] items-center gap-3">
            <Label htmlFor={line.productId} className="block text-[13px]">
              {productName(db, line.productId)}
              <span className="block text-xs font-normal text-muted-foreground">
                Remaining {qty(line.qty - line.fulfilled)}
                {order.kind === "sales" && ` · In stock ${qty(onHand(db, line.productId, order.warehouseId))}`}
                {db.products.find((p) => p.id === line.productId)?.binLocation && ` · Bin ${db.products.find((p) => p.id === line.productId)?.binLocation}`}
              </span>
            </Label>
            <Input aria-label={`Lot for ${productName(db, line.productId)}`} placeholder="Lot (optional)" maxLength={60} value={lots[line.productId] ?? ""} onChange={(e) => setLots({ ...lots, [line.productId]: e.target.value })} />
            <Input
              id={line.productId}
              type="number"
              min="0"
              step="any"
              value={values[line.productId] ?? ""}
              onChange={(e) => setValues({ ...values, [line.productId]: e.target.value })}
            />
          </div>
        ))}
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel={`Save ${copy.action.toLocaleLowerCase("en")}`} />
      </form>
    </Modal>
  );
}

/** Where the order stands in its life cycle: done steps, the current one, and what is still ahead. */
function OrderProgress({ db, order }: { db: Db; order: Order }) {
  const ordered = order.lines.reduce((s, l) => s + l.qty, 0);
  const moved = order.lines.reduce((s, l) => s + l.fulfilled, 0);
  const billed = order.lines.reduce((s, l) => s + l.invoiced, 0);
  const invoices = db.invoices.filter((i) => i.orderId === order.id);
  const paid = invoices.length > 0 && billed >= ordered && invoices.every((i) => invoiceOpen(db, i) <= 0);
  const confirmed = !["Quote", "Draft", "Pending Approval", "Rejected"].includes(order.status);
  const steps =
    order.kind === "sales"
      ? [
          { label: order.status === "Quote" ? "Quote" : "Created", done: true },
          { label: "Confirmed", done: confirmed },
          { label: moved && moved < ordered ? "Partly delivered" : "Delivered", done: moved >= ordered, partial: moved > 0 },
          { label: billed && billed < ordered ? "Partly invoiced" : "Invoiced", done: billed >= ordered, partial: billed > 0 },
          { label: "Paid", done: paid },
        ]
      : [
          { label: "Created", done: true },
          { label: "Approval", done: confirmed },
          { label: moved && moved < ordered ? "Partly received" : "Received", done: moved >= ordered, partial: moved > 0 },
          { label: billed && billed < ordered ? "Partly invoiced" : "Invoiced", done: billed >= ordered, partial: billed > 0 },
          { label: "Paid", done: paid },
        ];
  if (order.status === "Cancelled") return <p className="mb-4 rounded-md bg-muted px-3 py-2 text-[13px] text-muted-foreground">This order was cancelled{order.cancelReason ? `: ${order.cancelReason}` : "."}</p>;
  if (order.status === "Rejected") return <p className="mb-4 rounded-md bg-bad-soft px-3 py-2 text-[13px] text-bad">This purchase was rejected and will not move further.</p>;
  const current = steps.findIndex((step) => !step.done);
  return (
    <ol className="mb-4 flex items-center gap-2 overflow-x-auto rounded-lg border bg-card px-4 py-3" aria-label="Order progress">
      {steps.map((step, index) => {
        const state = step.done ? "done" : index === current ? "current" : "todo";
        return (
          <li key={step.label} className="flex shrink-0 items-center gap-2">
            <span
              className={cn(
                "flex size-6 items-center justify-center rounded-full border text-[11px] font-semibold",
                state === "done" && "border-primary bg-primary text-primary-foreground",
                state === "current" && "border-primary text-primary",
                state === "todo" && "text-muted-foreground",
              )}
              aria-hidden
            >
              {state === "done" ? <Check className="size-3.5" /> : index + 1}
            </span>
            <span className={cn("text-[13px] whitespace-nowrap", state === "todo" ? "text-muted-foreground" : "font-medium")}>
              {step.label}
              <span className="sr-only">{state === "done" ? " (done)" : state === "current" ? " (current step)" : ""}</span>
            </span>
            {index < steps.length - 1 && <span aria-hidden className={cn("mx-1 h-px w-8 sm:w-14", step.done ? "bg-primary" : "bg-border")} />}
          </li>
        );
      })}
    </ol>
  );
}

function ReturnDialog({ order, onClose }: { order: Order; onClose: () => void }) {
  const db = useDb();
  const returnable = order.lines.filter((l) => l.fulfilled > l.invoiced);
  const [values, setValues] = useState<Record<string, string>>({});
  const [reason, setReason] = useState("");
  const { error, submit } = useSubmit(onClose);

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(
      () => returnOrder(order.id, Object.fromEntries(Object.entries(values).map(([key, value]) => [key, Number(value)])), reason.trim()),
      "Return recorded. Stock and accounting were reversed together.",
    );
  }

  return (
    <Modal open onClose={onClose} title={`Return goods · ${order.id}`} description="Only delivered or received quantity that is not invoiced yet can be returned. Invoiced goods need a credit note.">
      <form onSubmit={handleSubmit} className="space-y-3">
        {returnable.map((line) => (
          <div key={line.productId} className="grid grid-cols-[1fr_96px] items-center gap-3">
            <Label htmlFor={`ret-${line.productId}`} className="block text-[13px]">
              {productName(db, line.productId)}
              <span className="block text-xs font-normal text-muted-foreground">Returnable {qty(line.fulfilled - line.invoiced)}</span>
            </Label>
            <Input id={`ret-${line.productId}`} type="number" min="0" max={line.fulfilled - line.invoiced} step="any" value={values[line.productId] ?? ""} onChange={(e) => setValues({ ...values, [line.productId]: e.target.value })} />
          </div>
        ))}
        <div className="space-y-1">
          <Label htmlFor="return-reason" className="text-xs">Reason</Label>
          <Input id="return-reason" required value={reason} onChange={(e) => setReason(e.target.value)} />
        </div>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Record return" danger />
      </form>
    </Modal>
  );
}

export function OrderDetailPage({ kind }: { kind: OrderKind }) {
  const { id } = useParams();
  const db = useDb();
  const { can } = useActor();
  const [dialog, setDialog] = useState<"fulfil" | "approve" | "reject" | "return" | "cancel" | null>(null);
  const copy = COPY[kind];
  const order = db.orders.find((o) => o.id === id && o.kind === kind);
  if (!order) return <EmptyState title="Order not found" />;

  const total = orderTotal(order);
  const open = order.status === "Approved" || order.status === "Partial";
  const canFulfil = open && can(kind === "sales" ? "sales.deliver" : "purchase.receive");
  const canInvoice = can("finance.write") && order.lines.some((l) => l.fulfilled > l.invoiced);
  const canReturn = can(kind === "sales" ? "sales.deliver" : "purchase.receive") && order.lines.some((l) => l.fulfilled > l.invoiced);
  const invoices = db.invoices.filter((i) => i.orderId === order.id);
  const expired = order.status === "Quote" && !!order.validUntil && order.validUntil < today();
  const canCancel = can(kind === "sales" ? "sales.write" : "purchase.write") && ["Quote", "Draft", "Approved", "Pending Approval"].includes(order.status) && order.fulfilments.length === 0;

  const lineColumns: Column<OrderLine>[] = [
    { header: "Product", cell: (l) => <span className="font-medium">{productName(db, l.productId)}</span> },
    { header: "Quantity", align: "right", mono: true, cell: (l) => qty(l.qty) },
    { header: kind === "sales" ? "Delivered" : "Received", align: "right", mono: true, cell: (l) => qty(l.fulfilled) },
    { header: kind === "sales" ? "To deliver" : "To receive", align: "right", mono: true, cell: (l) => (l.qty - l.fulfilled > 0 ? <span className="text-warn">{qty(l.qty - l.fulfilled)}</span> : "—"), text: (l) => l.qty - l.fulfilled },
    { header: "Invoiced", align: "right", mono: true, cell: (l) => qty(l.invoiced), optional: true },
    { header: "To invoice", align: "right", mono: true, cell: (l) => (l.fulfilled - l.invoiced > 0 ? qty(l.fulfilled - l.invoiced) : "—"), text: (l) => l.fulfilled - l.invoiced, optional: true },
    { header: "Unit price", align: "right", mono: true, cell: (l) => money(l.price), optional: true },
    { header: "Amount", align: "right", mono: true, cell: (l) => money(l.qty * l.price) },
  ];

  return (
    <>
      <PageHeader
        back={
          <Link to={copy.base} className="mb-2 inline-flex items-center gap-1 text-xs text-muted-foreground hover:text-foreground print:hidden">
            <ArrowLeft className="size-3.5" />{copy.title}
          </Link>
        }
        title={<span className="flex items-center gap-2.5">{order.id}<StatusBadge status={order.status} />{expired && <StatusBadge status="Expired" />}</span>}
        description={partnerName(db, order.partnerId)}
        actions={
          <>
            {canCancel && <Button variant="ghost" onClick={() => setDialog("cancel")}>Cancel order</Button>}
            {order.status === "Quote" && can("sales.write") && !expired && (
              <Button onClick={() => attempt(() => confirmQuote(order.id, order.version), "Quote converted to an order.")}>Convert to order</Button>
            )}
            {canReturn && <Button variant="outline" onClick={() => setDialog("return")}>Return goods</Button>}
            {order.status === "Draft" && can("purchase.write") && (
              <Button onClick={() => attempt(() => submitPurchase(order.id, order.version), "Submitted for approval.")}>Submit for approval</Button>
            )}
            {order.status === "Pending Approval" && can("purchase.decide") && (
              <>
                <Button variant="destructive" onClick={() => setDialog("reject")}>Reject</Button>
                <Button onClick={() => setDialog("approve")}>Approve</Button>
              </>
            )}
            {canInvoice && <Button variant="outline" onClick={() => attempt(() => postInvoice(order.id), "Invoice and journal entry created.")}>Issue invoice</Button>}
            {canFulfil && <Button onClick={() => setDialog("fulfil")}>{copy.action}</Button>}
            <Button variant="outline" onClick={() => window.print()}><Printer />Print / PDF</Button>
          </>
        }
      />

      <OrderProgress db={db} order={order} />
      <div className="space-y-4">
        {LIVE && kind === "purchase" && apiIdOf("order", order.id) && (
          <Card>
            <CardHeader title="AI approval summary" description="What is ordered, price history, anomaly checks and stock cover. The decision stays with the approver." />
            <div className="p-4"><NarrativePanel topic="purchase-order" orderId={apiIdOf("order", order.id)} label="Summarise this order" /></div>
          </Card>
        )}
        {LIVE && kind === "purchase" && apiIdOf("order", order.id) && (
          <AttachmentsCard ownerType="PurchaseOrder" ownerId={apiIdOf("order", order.id)!} canUpload={can("purchase.write") || can("purchase.receive")} />
        )}
        <Card>
          <DefinitionList
            items={[
              ["Date", date(order.date)],
              ["Warehouse", warehouseName(db, order.warehouseId)],
              ["Created by", order.createdBy],
              ["Version", `v${order.version}`],
              ["Net", <span className="num">{money(total.net)}</span>],
              ["VAT (demo)", <span className="num">{money(total.vat)}</span>],
              ["Total", <span className="num">{money(total.gross)}</span>],
              ["Note", order.note || "—"],
              ...(order.currency && order.currency !== "TRY"
                ? [["Currency", <span className="num">{order.currency} · 1 {order.currency} = {order.exchangeRate} TRY · {(total.gross / (order.exchangeRate || 1)).toFixed(2)} {order.currency}</span>] as [string, React.ReactNode]]
                : []),
              ...(order.validUntil ? [["Valid until", date(order.validUntil)] as [string, string]] : []),
            ]}
          />
        </Card>
        <Card>
          <CardHeader title="Lines" />
          <DataTable caption="Order lines" columns={lineColumns} rows={order.lines} rowKey={(l) => l.productId} />
        </Card>
        <div className="grid gap-4 lg:grid-cols-2">
          <Card>
            <CardHeader title={copy.doc} />
            {order.fulfilments.length + order.returns.length === 0 ? (
              <EmptyState title="No records yet" />
            ) : (
              <ul>
                {order.fulfilments.map((f) => (
                  <li key={f.id} className="border-b px-4 py-2.5 text-[13px] last:border-b-0">
                    <div className="flex justify-between gap-3"><span className="num font-medium">{f.id}</span><span className="text-xs text-muted-foreground">{date(f.date)} · {f.by}</span></div>
                    <p className="mt-0.5 text-xs text-muted-foreground">{f.lines.map((l) => `${productName(db, l.productId)} × ${qty(l.qty)}${l.lot ? ` (lot ${l.lot})` : ""}`).join(", ")}</p>
                  </li>
                ))}
                {order.returns.map((r) => (
                  <li key={r.id} className="border-b px-4 py-2.5 text-[13px] last:border-b-0">
                    <div className="flex justify-between gap-3"><span className="flex items-center gap-2"><span className="num font-medium">{r.id}</span><StatusBadge status="Return" /></span><span className="text-xs text-muted-foreground">{date(r.date)}</span></div>
                    <p className="mt-0.5 text-xs text-muted-foreground">{r.lines.map((l) => `${productName(db, l.productId)} × ${qty(l.qty)}`).join(", ")} · {r.reason}</p>
                  </li>
                ))}
              </ul>
            )}
          </Card>
          <Card>
            <CardHeader title={kind === "purchase" ? "Decisions & invoices" : "Invoices"} />
            {order.decisions.length + invoices.length === 0 ? (
              <EmptyState title="No records yet" />
            ) : (
              <ul>
                {order.decisions.map((d) => (
                  <li key={d.at} className="border-b px-4 py-2.5 text-[13px] last:border-b-0">
                    <div className="flex items-center justify-between gap-3"><StatusBadge status={d.decision} /><span className="text-xs text-muted-foreground">{d.by} · {dateTime(d.at)}</span></div>
                    {d.note && <p className="mt-1 text-xs text-muted-foreground">{d.note}</p>}
                  </li>
                ))}
                {invoices.map((invoice) => (
                  <li key={invoice.id} className="border-b px-4 py-2.5 text-[13px] last:border-b-0">
                    {can("finance.read") ? <Link className="num text-primary hover:underline" to={`/invoices/${invoice.id}`}>{invoice.id}</Link> : <span className="num">{invoice.id}</span>}
                    <span className="ml-2 text-xs text-muted-foreground">{date(invoice.date)}</span>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        </div>
        <AttachmentsPanel targetType="Order" targetId={order.id} canEdit={can(kind === "sales" ? "sales.write" : "purchase.write")} />
      </div>

      <FulfilDialog order={order} open={dialog === "fulfil"} onClose={() => setDialog(null)} />
      {dialog === "return" && <ReturnDialog order={order} onClose={() => setDialog(null)} />}
      <FormDialog
        open={dialog === "cancel"}
        onClose={() => setDialog(null)}
        title={`Cancel ${order.id}`}
        description="Only orders without deliveries or receipts can be cancelled. The order stays in the list with its reason."
        fields={[{ name: "reason", label: "Reason", type: "textarea", required: true }]}
        submitLabel="Cancel order"
        danger
        success="Order cancelled."
        onSubmit={(v) => cancelOrder(order.id, order.version, v.reason.trim())}
      />
      <FormDialog
        open={dialog === "approve" || dialog === "reject"}
        onClose={() => setDialog(null)}
        title={dialog === "reject" ? "Reject purchase" : "Approve purchase"}
        description={`${order.id} · ${money(total.gross)}`}
        fields={[{ name: "note", label: dialog === "reject" ? "Reason for rejection" : "Note (optional)", type: "textarea", required: dialog === "reject" }]}
        submitLabel={dialog === "reject" ? "Reject" : "Approve"}
        danger={dialog === "reject"}
        success="Decision saved."
        onSubmit={(v) => decidePurchase(order.id, dialog === "reject" ? "Rejected" : "Approved", v.note, order.version)}
      />
    </>
  );
}
