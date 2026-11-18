import { useMemo, useState } from "react";
import { ArrowLeftRight } from "lucide-react";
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
    { header: "Ürün", cell: (b) => <span className="font-medium">{productName(db, b.productId)}</span>, sort: (b) => productName(db, b.productId) },
    { header: "Depo", cell: (b) => warehouseName(db, b.warehouseId), sort: (b) => warehouseName(db, b.warehouseId) },
    { header: "Eldeki", align: "right", mono: true, cell: (b) => `${qty(b.qty)} ${unit(b.productId)}`, sort: (b) => b.qty },
    { header: "Ayrılan", align: "right", mono: true, cell: (b) => qty(reservedQty(db, b.productId, b.warehouseId)), optional: true },
    { header: "Kullanılabilir", align: "right", mono: true, cell: (b) => qty(available(b)), sort: available },
    { header: "Ort. maliyet", align: "right", mono: true, cell: (b) => money(b.avgCost), optional: true },
    { header: "Değer", align: "right", mono: true, cell: (b) => money(b.qty * b.avgCost), sort: (b) => b.qty * b.avgCost },
    { header: "Uyarı", cell: (b) => (belowThreshold(b) ? <Badge tone="warn">Eşik altında</Badge> : null) },
  ];
  const movementColumns: Column<Movement>[] = [
    { header: "No", cell: (m) => m.id, mono: true },
    { header: "Tarih", cell: (m) => date(m.date), mono: true, sort: (m) => m.date },
    { header: "Tür", cell: (m) => <Badge tone={m.type.includes("Giriş") ? "ok" : "neutral"}>{m.type}</Badge>, sort: (m) => m.type },
    { header: "Ürün", cell: (m) => productName(db, m.productId), sort: (m) => productName(db, m.productId) },
    { header: "Depo", cell: (m) => warehouseName(db, m.warehouseId), optional: true },
    { header: "Miktar", align: "right", mono: true, cell: (m) => qty(m.qty) },
    { header: "Birim maliyet", align: "right", mono: true, cell: (m) => money(m.unitCost), optional: true },
    { header: "Kaynak", cell: (m) => m.source, optional: true },
  ];

  const productOptions = db.products.filter((p) => p.active).map((p) => ({ value: p.id, label: p.name }));
  const warehouseOptions = db.warehouses.filter((w) => w.active).map((w) => ({ value: w.id, label: w.name }));

  return (
    <>
      <PageHeader
        title="Stok Durumu"
        description="Kullanılabilir miktar, eldeki stoktan açık satış siparişlerini düşer."
        actions={can("stock.move") && <Button onClick={() => setMoving(true)}><ArrowLeftRight />Stok hareketi</Button>}
      />
      <StatGrid>
        <Stat label="Toplam stok değeri" value={money(stockValue(db, warehouseId || undefined))} />
        <Stat label="Stoklu kalem" value={balances.length} />
        <Stat label="Eşik altındaki ürün" value={lowStock(db).length} tone={lowStock(db).length ? "warn" : undefined} hint="Tüm depolar" />
        <Stat label="Hareket sayısı" value={movements.length} />
      </StatGrid>
      <Tabs
        value={tab}
        onChange={setTab}
        tabs={[
          { id: "balances", label: "Bakiyeler" },
          { id: "movements", label: "Hareket defteri" },
        ]}
      />
      <Card>
        {(() => {
          const filter = (
            <Select aria-label="Depo" className="w-44" value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
              <option value="">Tüm depolar</option>
              {db.warehouses.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
            </Select>
          );
          return tab === "balances" ? (
            <DataTable caption="Stok bakiyeleri" columns={balanceColumns} rows={balances} rowKey={key} search={(b) => productName(db, b.productId)} searchPlaceholder="Ürün ara" toolbar={filter} />
          ) : (
            <DataTable caption="Stok hareketleri" columns={movementColumns} rows={movements} rowKey={(m) => m.id} search={(m) => `${m.id} ${productName(db, m.productId)} ${m.source}`} searchPlaceholder="Ürün veya kaynak ara" toolbar={filter} />
          );
        })()}
      </Card>
      <FormDialog
        open={moving}
        onClose={() => setMoving(false)}
        title="Stok hareketi"
        description="Geçmiş hareketler düzenlenmez, düzeltme için yeni hareket girilir."
        fields={[
          { name: "type", label: "Hareket türü", type: "select", full: true, options: ["Giriş", "Çıkış", "Transfer"].map((value) => ({ value, label: value })) },
          { name: "productId", label: "Ürün", type: "select", options: productOptions, full: true },
          { name: "warehouseId", label: "Depo", type: "select", options: warehouseOptions },
          { name: "toWarehouseId", label: "Hedef depo", type: "select", options: warehouseOptions, hint: "Yalnızca transferde" },
          { name: "qty", label: "Miktar", type: "number", min: 0, required: true },
          { name: "unitCost", label: "Birim maliyet (₺)", type: "number", min: 0, hint: "Yalnızca girişte" },
          { name: "reason", label: "Açıklama", required: true },
        ]}
        submitLabel="Hareketi kaydet"
        success="Stok hareketi kaydedildi."
        onSubmit={(v) =>
          applyMovement({
            type: v.type as "Giriş" | "Çıkış" | "Transfer",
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
