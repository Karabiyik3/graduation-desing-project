import { useCallback, useMemo, useState } from "react";
import { ScanButton } from "@/components/scanner";
import { ArrowLeftRight, ClipboardList } from "lucide-react";
import { Modal, ModalFooter } from "@/components/ui/dialogs";
import { ErrorNote, useSubmit } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import type { FormEvent } from "react";
import { StockForecastCard } from "@/components/insights";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { FormDialog } from "@/components/ui/dialogs";
import { Select } from "@/components/ui/input";
import { Badge, PageHeader, Stat, StatGrid, StatusBadge, Tabs, useTab } from "@/components/ui/kit";
import { api } from "@/lib/api";
import { LIVE } from "@/lib/mode";
import { keyOf } from "@/data/live";
import { lowStock, onHand, partnerName, productName, reservedQty, stockValue, warehouseName } from "@/data/selectors";
import { applyMovement, createOrder, today, useDb } from "@/data/store";
import { lastPurchase, reorderSuggestions, stockAging, supplierPrices } from "@/data/reports";
import { attempt } from "@/components/ui/kit";
import { Input } from "@/components/ui/input";
import { useNavigate } from "react-router-dom";
import type { Balance, Movement } from "@/data/types";
import { useActor } from "@/hooks/use-auth";
import { date, money, qty } from "@/lib/format";

const key = (b: Balance) => `${b.productId}:${b.warehouseId}`;

export function InventoryPage() {
  const db = useDb();
  const { can } = useActor();
  const [tab, setTab] = useTab("balances");
  const [warehouseId, setWarehouseId] = useState("");
  const [moving, setMoving] = useState(false);
  const [counting, setCounting] = useState(false);
  const balances = useMemo(
    () => db.balances.filter((b) => b.qty > 0 && (!warehouseId || b.warehouseId === warehouseId)),
    [db.balances, warehouseId],
  );
  const movements = useMemo(
    () => db.movements.filter((m) => !warehouseId || m.warehouseId === warehouseId).sort((a, b) => b.date.localeCompare(a.date) || b.id.localeCompare(a.id)),
    [db.movements, warehouseId],
  );

  const unit = (id: string) => db.products.find((p) => p.id === id)?.unit ?? "";
  const available = (b: Balance) => b.qty - reservedQty(db, b.productId, b.warehouseId);
  const belowThreshold = (b: Balance) => onHand(db, b.productId) <= (db.products.find((p) => p.id === b.productId)?.reorderLevel ?? 0);

  const balanceColumns: Column<Balance>[] = [
    { header: "Product", cell: (b) => <span className="font-medium">{productName(db, b.productId)}</span>, sort: (b) => productName(db, b.productId) },
    { header: "Warehouse", cell: (b) => warehouseName(db, b.warehouseId), sort: (b) => warehouseName(db, b.warehouseId) },
    { header: "Bin", cell: (b) => db.products.find((p) => p.id === b.productId)?.binLocation || "—", mono: true, optional: true },
    { header: "On hand", align: "right", mono: true, cell: (b) => `${qty(b.qty)} ${unit(b.productId)}`, sort: (b) => b.qty },
    { header: "Reserved", align: "right", mono: true, cell: (b) => qty(reservedQty(db, b.productId, b.warehouseId)), optional: true },
    { header: "Available", align: "right", mono: true, cell: (b) => qty(available(b)), sort: available },
    { header: "Avg. cost", align: "right", mono: true, cell: (b) => money(b.avgCost), optional: true },
    { header: "Value", align: "right", mono: true, cell: (b) => money(b.qty * b.avgCost), sort: (b) => b.qty * b.avgCost },
    { header: "Alert", cell: (b) => (belowThreshold(b) ? <Badge tone="warn">Below reorder level</Badge> : null) },
  ];
  const movementColumns: Column<Movement>[] = [
    { header: "No", cell: (m) => m.id, mono: true },
    { header: "Date", cell: (m) => date(m.date), mono: true, sort: (m) => m.date },
    { header: "Type", cell: (m) => <Badge tone={m.type.includes("In") ? "ok" : "neutral"}>{m.type}</Badge>, sort: (m) => m.type },
    { header: "Product", cell: (m) => productName(db, m.productId), sort: (m) => productName(db, m.productId) },
    { header: "Warehouse", cell: (m) => warehouseName(db, m.warehouseId), optional: true },
    { header: "Quantity", align: "right", mono: true, cell: (m) => qty(m.qty) },
    { header: "Unit cost", align: "right", mono: true, cell: (m) => money(m.unitCost), optional: true },
    { header: "Source", cell: (m) => m.source, optional: true },
  ];

  const productOptions = db.products.filter((p) => p.active).map((p) => ({ value: p.id, label: p.name }));
  const warehouseOptions = db.warehouses.filter((w) => w.active).map((w) => ({ value: w.id, label: w.name }));

  return (
    <>
      <PageHeader
        title="Stock levels"
        description="Available quantity is on-hand stock minus open sales orders."
        actions={can("stock.move") && (
          <>
            <Button variant="outline" onClick={() => setCounting(true)}><ClipboardList />Stock count</Button>
            <Button onClick={() => setMoving(true)}><ArrowLeftRight />Stock movement</Button>
          </>
        )}
      />
      <StatGrid>
        <Stat label="Total stock value" value={money(stockValue(db, warehouseId || undefined))} />
        <Stat label="Stocked items" value={balances.length} />
        <Stat label="Products below reorder level" value={lowStock(db).length} tone={lowStock(db).length ? "warn" : undefined} hint="All warehouses" />
        <Stat label="Movements" value={movements.length} />
      </StatGrid>
      <div className="mb-4"><StockForecastCard /></div>
      <Tabs
        value={tab}
        onChange={setTab}
        tabs={[
          { id: "balances", label: "Balances" },
          { id: "movements", label: "Movement ledger" },
          { id: "aging", label: "Stock ageing" },
          ...(can("purchase.write") ? [{ id: "reorder", label: "Reorder", count: reorderSuggestions(db).length }] : []),
          ...(can("purchase.read") ? [{ id: "prices", label: "Purchase prices" }] : []),
          { id: "lots", label: "Lot trace" },
        ]}
      />
      <Card>
        {(() => {
          const filter = (
            <Select aria-label="Warehouse" className="w-44" value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
              <option value="">All warehouses</option>
              {db.warehouses.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
            </Select>
          );
          if (tab === "aging") return <AgingTab />;
          if (tab === "reorder") return <ReorderTab />;
          if (tab === "prices") return <PricesTab />;
          if (tab === "lots") return <LotTraceTab />;
          return tab === "balances" ? (
            <DataTable caption="Stock balances" columns={balanceColumns} rows={balances} rowKey={key} search={(b) => productName(db, b.productId)} searchPlaceholder="Search product" toolbar={filter} />
          ) : (
            <DataTable caption="Stock movements" columns={movementColumns} rows={movements} rowKey={(m) => m.id} search={(m) => `${m.id} ${productName(db, m.productId)} ${m.source}`} searchPlaceholder="Search product or source" toolbar={filter} />
          );
        })()}
      </Card>
      {counting && <StockCountDialog onClose={() => setCounting(false)} />}
      <FormDialog
        open={moving}
        onClose={() => setMoving(false)}
        title="Stock movement"
        description="Past movements are never edited; enter a new movement to correct them."
        fields={[
          { name: "type", label: "Movement type", type: "select", full: true, options: ["In", "Out", "Transfer"].map((value) => ({ value, label: value })) },
          { name: "productId", label: "Product", type: "select", options: productOptions, full: true },
          { name: "warehouseId", label: "Warehouse", type: "select", options: warehouseOptions },
          { name: "toWarehouseId", label: "Target warehouse", type: "select", options: warehouseOptions, hint: "Transfers only" },
          { name: "qty", label: "Quantity", type: "number", min: 0, required: true },
          { name: "unitCost", label: "Unit cost (₺)", type: "number", min: 0, hint: "Stock-in only" },
          { name: "reason", label: "Reason", required: true },
        ]}
        submitLabel="Save movement"
        success="Stock movement saved."
        onSubmit={(v) =>
          applyMovement({
            type: v.type as "In" | "Out" | "Transfer",
            productId: v.productId,
            warehouseId: v.warehouseId,
            toWarehouseId: v.toWarehouseId,
            qty: Number(v.qty),
            unitCost: v.unitCost ? Number(v.unitCost) : undefined,
            reason: v.reason.trim(),
          })
        }
      />
    </>
  );
}

function AgingTab() {
  const db = useDb();
  const rows = stockAging(db, today());
  type Row = (typeof rows)[number];
  const band = (days: number | null) => (days === null ? "No movement" : days > 180 ? "Over 180 days" : days > 90 ? "91–180 days" : days > 30 ? "31–90 days" : "Up to 30 days");
  const columns: Column<Row>[] = [
    { header: "Product", cell: (r) => <span className="font-medium">{productName(db, r.productId)}</span>, sort: (r) => productName(db, r.productId) },
    { header: "Warehouse", cell: (r) => warehouseName(db, r.warehouseId), optional: true },
    { header: "On hand", align: "right", mono: true, cell: (r) => qty(r.qty) },
    { header: "Value", align: "right", mono: true, cell: (r) => money(r.value), sort: (r) => r.value },
    { header: "Last movement", cell: (r) => date(r.lastMovement.slice(0, 10)), mono: true, sort: (r) => r.lastMovement },
    { header: "Days idle", align: "right", mono: true, cell: (r) => r.days ?? "—", sort: (r) => r.days ?? 9999 },
    { header: "Band", cell: (r) => <Badge tone={r.days === null || r.days > 90 ? "warn" : "neutral"}>{band(r.days)}</Badge>, text: (r) => band(r.days) },
  ];
  return <DataTable caption="Stock ageing" columns={columns} rows={rows} rowKey={key} search={(r) => productName(db, r.productId)} searchPlaceholder="Search product" emptyTitle="No stock on hand" />;
}

function ReorderTab() {
  const db = useDb();
  const navigate = useNavigate();
  const rows = reorderSuggestions(db);
  const suppliers = db.partners.filter((p) => p.kind === "Supplier" && p.active);
  const warehouses = db.warehouses.filter((w) => w.active);
  const [picked, setPicked] = useState<Record<string, string>>({});
  const [supplierId, setSupplierId] = useState(() => lastPurchase(db, rows[0]?.product.id ?? "")?.partnerId ?? suppliers[0]?.id ?? "");
  const [warehouseId, setWarehouseId] = useState(warehouses[0]?.id ?? "");
  const amount = (id: string, fallback: number) => picked[id] ?? String(fallback);
  const selected = rows.filter((r) => Number(amount(r.product.id, r.suggested)) > 0);

  function create() {
    const lines = selected.map((r) => {
      const last = lastPurchase(db, r.product.id);
      const avg = db.balances.find((b) => b.productId === r.product.id)?.avgCost ?? 0;
      return { productId: r.product.id, qty: Number(amount(r.product.id, r.suggested)), price: last?.price ?? (avg || 1), vat: last?.vat ?? 20 };
    });
    attempt(
      () => Promise.resolve(createOrder({ kind: "purchase", partnerId: supplierId, warehouseId, note: "Created from reorder suggestions", lines })).then((id) => { if (typeof id === "string") navigate(`/purchasing/${id}`); }),
      "Purchase draft created. Submit it for approval from the order screen.",
    );
  }

  if (rows.length === 0) return <p className="px-4 py-10 text-center text-[13px] text-muted-foreground">Every product is above its reorder level or already on order.</p>;
  return (
    <div>
      <div className="flex flex-wrap items-end gap-2 border-b p-2.5">
        <Select aria-label="Supplier" className="w-52" value={supplierId} onChange={(e) => setSupplierId(e.target.value)}>
          {suppliers.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
        </Select>
        <Select aria-label="Receiving warehouse" className="w-44" value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
          {warehouses.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
        </Select>
        <Button className="ml-auto" disabled={!selected.length || !supplierId} onClick={create}>Create purchase draft ({selected.length})</Button>
      </div>
      <table className="w-full text-[13px]">
        <caption className="sr-only">Reorder suggestions</caption>
        <thead><tr className="border-b text-left text-xs text-muted-foreground"><th className="px-3 py-2 font-medium">Product</th><th className="px-3 py-2 text-right font-medium">On hand</th><th className="px-3 py-2 text-right font-medium">On order</th><th className="hidden px-3 py-2 text-right font-medium md:table-cell">Reorder level</th><th className="hidden px-3 py-2 font-medium md:table-cell">Last purchase</th><th className="px-3 py-2 text-right font-medium">Order qty</th></tr></thead>
        <tbody>
          {rows.map((r) => {
            const last = lastPurchase(db, r.product.id);
            return (
              <tr key={r.product.id} className="border-b last:border-b-0">
                <td className="px-3 py-1.5 font-medium">{r.product.name}</td>
                <td className="num px-3 py-1.5 text-right">{qty(r.stock)}</td>
                <td className="num px-3 py-1.5 text-right">{qty(r.onOrder)}</td>
                <td className="num hidden px-3 py-1.5 text-right md:table-cell">{qty(r.product.reorderLevel)}</td>
                <td className="hidden px-3 py-1.5 text-xs text-muted-foreground md:table-cell">{last ? `${money(last.price)} · ${partnerName(db, last.partnerId)}` : "—"}</td>
                <td className="px-3 py-1.5 text-right"><Input aria-label={`Order quantity for ${r.product.name}`} className="ml-auto w-24 text-right" type="number" min="0" value={amount(r.product.id, r.suggested)} onChange={(e) => setPicked({ ...picked, [r.product.id]: e.target.value })} /></td>
              </tr>
            );
          })}
        </tbody>
      </table>
      <p className="border-t px-3 py-2 text-xs text-muted-foreground">Suggested quantity fills stock up to twice the reorder level, minus what is already on order. The draft still needs approval.</p>
    </div>
  );
}

function PricesTab() {
  const db = useDb();
  const rows = supplierPrices(db);
  type Row = (typeof rows)[number];
  const columns: Column<Row>[] = [
    { header: "Product", cell: (r) => <span className="font-medium">{productName(db, r.productId)}</span>, sort: (r) => productName(db, r.productId) },
    { header: "Supplier", cell: (r) => partnerName(db, r.partnerId), sort: (r) => partnerName(db, r.partnerId) },
    { header: "Last price", align: "right", mono: true, cell: (r) => money(r.last), sort: (r) => r.last },
    { header: "Last order", cell: (r) => date(r.lastDate), mono: true, optional: true },
    { header: "Lowest", align: "right", mono: true, cell: (r) => money(r.min), optional: true },
    { header: "Highest", align: "right", mono: true, cell: (r) => money(r.max), optional: true },
    { header: "Orders", align: "right", mono: true, cell: (r) => r.orders, optional: true },
  ];
  return <DataTable caption="Purchase prices" columns={columns} rows={rows} rowKey={(r) => `${r.productId}|${r.partnerId}`} search={(r) => `${productName(db, r.productId)} ${partnerName(db, r.partnerId)}`} searchPlaceholder="Search product or supplier" emptyTitle="No purchase orders yet" />;
}

/**
 * Count sheet for one warehouse. Differences are posted as ordinary stock-in (at average cost)
 * and stock-out movements with the count as the reason, so the ledger stays append-only.
 */
function StockCountDialog({ onClose }: { onClose: () => void }) {
  const db = useDb();
  const warehouses = db.warehouses.filter((w) => w.active);
  const [warehouseId, setWarehouseId] = useState(warehouses[0]?.id ?? "");
  const [counted, setCounted] = useState<Record<string, string>>({});
  const { error, pending, submit } = useSubmit(onClose);
  const rows = db.products
    .filter((p) => p.active)
    .map((p) => {
      const balance = db.balances.find((b) => b.productId === p.id && b.warehouseId === warehouseId);
      const system = balance?.qty ?? 0;
      const value = counted[p.id];
      const diff = value === undefined || value === "" ? 0 : Number(value) - system;
      return { product: p, system, avgCost: balance?.avgCost ?? 0, value, diff };
    });
  const changes = rows.filter((r) => r.diff !== 0);
  const [scanNote, setScanNote] = useState<string | null>(null);
  // A scan adds one unit to the product whose code (or name) matches.
  const scanned = useCallback((code: string) => {
    const product = db.products.find((p) => p.id.toLowerCase() === code.toLowerCase() || p.name.toLowerCase() === code.toLowerCase());
    if (!product) { setScanNote(`Unknown code ${code}`); return; }
    setCounted((current) => ({ ...current, [product.id]: String((Number(current[product.id]) || 0) + 1) }));
    setScanNote(`${product.name} +1`);
  }, [db.products]);

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const reason = `Stock count ${today()} · ${warehouseName(db, warehouseId)}`;
    submit(async () => {
      for (const r of changes) {
        if (r.diff > 0 && r.avgCost <= 0) throw new Error(`${r.product.name}: no average cost to value the surplus. Enter it as a stock-in movement with a unit cost.`);
      }
      for (const r of changes) {
        await applyMovement({ type: r.diff > 0 ? "In" : "Out", productId: r.product.id, warehouseId, qty: Math.abs(r.diff), unitCost: r.diff > 0 ? r.avgCost : undefined, reason });
      }
    }, changes.length ? `Count posted: ${changes.length} adjustment(s).` : "No differences to post.");
  }

  return (
    <Modal open onClose={onClose} wide title="Stock count" description="Enter the counted quantity; leave a row empty when it was not counted. Differences are posted as stock movements.">
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="flex flex-wrap items-end gap-3">
          <div className="space-y-1">
            <Label htmlFor="count-wh" className="text-xs">Warehouse</Label>
            <Select id="count-wh" className="w-56" value={warehouseId} onChange={(e) => { setWarehouseId(e.target.value); setCounted({}); }}>
              {warehouses.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
            </Select>
          </div>
          <ScanButton label="Scan to count" onCode={scanned} />
          {scanNote && <span className="text-xs text-muted-foreground">{scanNote}</span>}
        </div>
        <div className="max-h-[50vh] overflow-y-auto rounded-md border">
          <table className="w-full text-[13px]">
            <caption className="sr-only">Count sheet</caption>
            <thead className="sticky top-0 bg-card"><tr className="border-b text-left text-xs text-muted-foreground"><th className="px-3 py-1.5 font-medium">Product</th><th className="px-3 py-1.5 text-right font-medium">System</th><th className="px-3 py-1.5 text-right font-medium">Counted</th><th className="px-3 py-1.5 text-right font-medium">Difference</th></tr></thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.product.id} className="border-b last:border-b-0">
                  <td className="px-3 py-1">{r.product.name}</td>
                  <td className="num px-3 py-1 text-right">{qty(r.system)} {r.product.unit}</td>
                  <td className="px-3 py-1 text-right"><Input aria-label={`Counted ${r.product.name}`} className="ml-auto h-7 w-24 text-right" type="number" min="0" step="any" value={r.value ?? ""} onChange={(e) => setCounted({ ...counted, [r.product.id]: e.target.value })} /></td>
                  <td className={`num px-3 py-1 text-right ${r.diff < 0 ? "text-bad" : r.diff > 0 ? "text-ok" : "text-muted-foreground"}`}>{r.diff ? (r.diff > 0 ? "+" : "") + qty(r.diff) : "—"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <p className="text-xs text-muted-foreground">{changes.length} difference(s) · value {money(changes.reduce((s, r) => s + r.diff * r.avgCost, 0))} at average cost</p>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel={pending ? "Posting…" : "Post count"} />
      </form>
    </Modal>
  );
}

interface LotRow { kind: "Receipt" | "Delivery"; orderId: string; partnerId: string; productId: string; qty: number; date: string }

/** Where a lot came from and which customers received it. */
function LotTraceTab() {
  const db = useDb();
  const [lot, setLot] = useState("");
  const [rows, setRows] = useState<LotRow[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function search(event: FormEvent) {
    event.preventDefault();
    const wanted = lot.trim();
    if (!wanted) return;
    setError(null);
    if (!LIVE) {
      setRows(db.orders.flatMap((o) => o.fulfilments.flatMap((f) => f.lines.filter((l) => l.lot === wanted).map((l) => ({
        kind: o.kind === "purchase" ? "Receipt" as const : "Delivery" as const, orderId: o.id, partnerId: o.partnerId, productId: l.productId, qty: l.qty, date: f.date,
      })))).sort((a, b) => a.date.localeCompare(b.date)));
      return;
    }
    try {
      const found = await api.get<{ kind: "Receipt" | "Delivery"; orderNumber: string; partnerId: string; productId: string; quantity: number; postedAt: string }[]>(`/v1/lots/${encodeURIComponent(wanted)}`);
      setRows(found.map((r) => ({ kind: r.kind, orderId: r.orderNumber, partnerId: keyOf(r.partnerId), productId: keyOf(r.productId), qty: r.quantity, date: r.postedAt.slice(0, 10) })));
    } catch (err) {
      setError(err instanceof Error ? err.message : "The lot could not be traced.");
    }
  }

  const columns: Column<LotRow>[] = [
    { header: "Date", cell: (r) => date(r.date), mono: true },
    { header: "Movement", cell: (r) => <StatusBadge status={r.kind} /> },
    { header: "Order", cell: (r) => r.orderId, mono: true },
    { header: "Partner", cell: (r) => partnerName(db, r.partnerId) },
    { header: "Product", cell: (r) => productName(db, r.productId) },
    { header: "Quantity", align: "right", mono: true, cell: (r) => qty(r.qty) },
  ];
  return (
    <div className="space-y-3 p-4">
      <form onSubmit={search} className="flex items-center gap-2">
        <Input aria-label="Lot number" className="w-56" placeholder="Lot number" value={lot} onChange={(e) => setLot(e.target.value)} />
        <Button type="submit" variant="outline">Trace</Button>
      </form>
      {error && <ErrorNote>{error}</ErrorNote>}
      {rows && <DataTable<LotRow> caption="Lot trace" columns={columns} rows={rows} rowKey={(r) => `${r.kind}:${r.orderId}:${r.productId}:${r.date}`} emptyTitle="No receipt or delivery with this lot" />}
    </div>
  );
}
