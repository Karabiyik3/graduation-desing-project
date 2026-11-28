import { useMemo, useState } from "react";
import { ArrowLeftRight } from "lucide-react";
import { StockForecastCard } from "@/components/insights";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { FormDialog } from "@/components/ui/dialogs";
import { Select } from "@/components/ui/input";
import { Badge, PageHeader, Stat, StatGrid, Tabs, useTab } from "@/components/ui/kit";
import { lowStock, onHand, productName, reservedQty, stockValue, warehouseName } from "@/data/selectors";
import { applyMovement, useDb } from "@/data/store";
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
        title="Stock Levels"
        description="Available quantity is on-hand stock minus open sales orders."
        actions={can("stock.move") && <Button onClick={() => setMoving(true)}><ArrowLeftRight />Stock movement</Button>}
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
          return tab === "balances" ? (
            <DataTable caption="Stock balances" columns={balanceColumns} rows={balances} rowKey={key} search={(b) => productName(db, b.productId)} searchPlaceholder="Search product" toolbar={filter} />
          ) : (
            <DataTable caption="Stock movements" columns={movementColumns} rows={movements} rowKey={(m) => m.id} search={(m) => `${m.id} ${productName(db, m.productId)} ${m.source}`} searchPlaceholder="Search product or source" toolbar={filter} />
          );
        })()}
      </Card>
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
