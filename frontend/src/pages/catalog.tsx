import { useState } from "react";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { FormDialog, type Field } from "@/components/ui/dialogs";
import { Select } from "@/components/ui/input";
import { Badge, PageHeader, StatusBadge, Tabs, useTab } from "@/components/ui/kit";
import { onHand } from "@/data/selectors";
import { saveProduct, savePartner, saveWarehouse, useDb } from "@/data/store";
import type { Partner, Product, ProductType, Warehouse } from "@/data/types";
import { useActor } from "@/hooks/use-auth";
import { money, qty } from "@/lib/format";

const ACTIVE_OPTIONS = [
  { value: "true", label: "Aktif" },
  { value: "false", label: "Pasif" },
];
const options = (values: string[]) => values.map((value) => ({ value, label: value }));

export function CatalogPage() {
  const db = useDb();
  const { can } = useActor();
  const [tab, setTab] = useTab("products");
  const [product, setProduct] = useState<Product | "new" | null>(null);
  const [warehouse, setWarehouse] = useState<Warehouse | "new" | null>(null);
  const writable = can("catalog.write");

  const productColumns: Column<Product>[] = [
    { header: "Kod", cell: (p) => p.id, mono: true, sort: (p) => p.id },
    { header: "Ürün", cell: (p) => <span className="font-medium">{p.name}</span>, sort: (p) => p.name },
    { header: "Tür", cell: (p) => <Badge>{p.type}</Badge>, sort: (p) => p.type, optional: true },
    { header: "Stok", align: "right", mono: true, cell: (p) => `${qty(onHand(db, p.id))} ${p.unit}`, sort: (p) => onHand(db, p.id) },
    { header: "Eşik", align: "right", mono: true, cell: (p) => qty(p.reorderLevel), optional: true },
    { header: "Satış fiyatı", align: "right", mono: true, cell: (p) => (p.salePrice ? money(p.salePrice) : "—"), optional: true },
    { header: "Durum", cell: (p) => <StatusBadge status={p.active ? "Aktif" : "Pasif"} /> },
  ];
  const warehouseColumns: Column<Warehouse>[] = [
    { header: "Kod", cell: (w) => w.id, mono: true },
    { header: "Depo", cell: (w) => <span className="font-medium">{w.name}</span> },
    { header: "Şehir", cell: (w) => w.city },
    { header: "Durum", cell: (w) => <StatusBadge status={w.active ? "Aktif" : "Pasif"} /> },
  ];

  const isNewProduct = product === "new";
  const editProduct = product && product !== "new" ? product : null;
  const productFields: Field[] = [
    { name: "id", label: "Ürün kodu", required: true, disabled: !isNewProduct },
    { name: "name", label: "Ürün adı", required: true },
    { name: "type", label: "Tür", type: "select", options: options(["Hammadde", "Mamul", "Ticari"]) },
    { name: "unit", label: "Birim", type: "select", options: options(["adet", "paket", "m", "kg", "L"]) },
    { name: "reorderLevel", label: "Yeniden sipariş eşiği", type: "number", min: 0, required: true },
    { name: "salePrice", label: "Satış fiyatı (₺)", type: "number", min: 0, required: true },
    { name: "active", label: "Durum", type: "select", options: ACTIVE_OPTIONS, full: true },
  ];
  const isNewWarehouse = warehouse === "new";
  const editWarehouse = warehouse && warehouse !== "new" ? warehouse : null;

  return (
    <>
      <PageHeader
        title="Ürün ve Depo"
        description="Stok hareketlerinin dayandığı temel tanımlar."
        actions={
          writable && (
            <Button onClick={() => (tab === "products" ? setProduct("new") : setWarehouse("new"))}>
              <Plus />
              {tab === "products" ? "Yeni ürün" : "Yeni depo"}
            </Button>
          )
        }
      />
      <Tabs
        value={tab}
        onChange={setTab}
        tabs={[
          { id: "products", label: "Ürünler", count: db.products.length },
          { id: "warehouses", label: "Depolar", count: db.warehouses.length },
        ]}
      />
      <Card>
        {tab === "products" ? (
          <DataTable caption="Ürünler" columns={productColumns} rows={db.products} rowKey={(p) => p.id} search={(p) => `${p.id} ${p.name}`} searchPlaceholder="Kod veya ad ara" onRowClick={writable ? setProduct : undefined} />
        ) : (
          <DataTable caption="Depolar" columns={warehouseColumns} rows={db.warehouses} rowKey={(w) => w.id} onRowClick={writable ? setWarehouse : undefined} />
        )}
      </Card>

      <FormDialog
        open={!!product}
        onClose={() => setProduct(null)}
        title={isNewProduct ? "Yeni ürün" : "Ürünü düzenle"}
        fields={productFields}
        initial={
          editProduct
            ? { ...editProduct, reorderLevel: String(editProduct.reorderLevel), salePrice: String(editProduct.salePrice), active: String(editProduct.active) }
            : { active: "true", salePrice: "0", reorderLevel: "0" }
        }
        success="Ürün kaydedildi."
        onSubmit={(v) =>
          saveProduct(
            { id: v.id.trim(), name: v.name.trim(), type: v.type as ProductType, unit: v.unit, reorderLevel: Number(v.reorderLevel), salePrice: Number(v.salePrice), active: v.active === "true" },
            isNewProduct,
          )
        }
      />
      <FormDialog
        open={!!warehouse}
        onClose={() => setWarehouse(null)}
        title={isNewWarehouse ? "Yeni depo" : "Depoyu düzenle"}
        fields={[
          { name: "id", label: "Depo kodu", required: true, disabled: !isNewWarehouse },
          { name: "name", label: "Depo adı", required: true },
          { name: "city", label: "Şehir", required: true },
          { name: "active", label: "Durum", type: "select", options: ACTIVE_OPTIONS, full: true },
        ]}
        initial={editWarehouse ? { ...editWarehouse, active: String(editWarehouse.active) } : { active: "true" }}
        success="Depo kaydedildi."
        onSubmit={(v) => saveWarehouse({ id: v.id.trim(), name: v.name.trim(), city: v.city.trim(), active: v.active === "true" }, isNewWarehouse)}
      />
    </>
  );
}

export function PartnersPage() {
  const db = useDb();
  const { can } = useActor();
  const [kind, setKind] = useState("");
  const [editing, setEditing] = useState<Partner | "new" | null>(null);
  const writable = can("partners.write");
  const current = editing && editing !== "new" ? editing : null;
  const columns: Column<Partner>[] = [
    { header: "Kod", cell: (p) => p.id, mono: true, sort: (p) => p.id },
    { header: "Ünvan", cell: (p) => <span className="font-medium">{p.name}</span>, sort: (p) => p.name },
    { header: "Tür", cell: (p) => <Badge tone={p.kind === "Müşteri" ? "info" : "neutral"}>{p.kind}</Badge> },
    { header: "Vergi no", cell: (p) => p.taxNo, mono: true, optional: true },
    { header: "Şehir", cell: (p) => p.city, optional: true },
    { header: "Vade", align: "right", mono: true, cell: (p) => `${p.termDays} gün`, optional: true },
    { header: "Durum", cell: (p) => <StatusBadge status={p.active ? "Aktif" : "Pasif"} /> },
  ];
  return (
    <>
      <PageHeader
        title="İş Ortakları"
        description="Müşteri ve tedarikçi kayıtları."
        actions={writable && <Button onClick={() => setEditing("new")}><Plus />Yeni iş ortağı</Button>}
      />
      <Card>
        <DataTable
          caption="İş ortakları"
          columns={columns}
          rows={db.partners.filter((p) => !kind || p.kind === kind)}
          rowKey={(p) => p.id}
          search={(p) => `${p.id} ${p.name} ${p.city}`}
          searchPlaceholder="Ünvan, kod veya şehir ara"
          onRowClick={writable ? setEditing : undefined}
          toolbar={
            <Select aria-label="Tür" className="w-36" value={kind} onChange={(e) => setKind(e.target.value)}>
              <option value="">Tüm türler</option>
              <option>Müşteri</option>
              <option>Tedarikçi</option>
            </Select>
          }
        />
      </Card>
      <FormDialog
        open={!!editing}
        onClose={() => setEditing(null)}
        title={current ? "İş ortağını düzenle" : "Yeni iş ortağı"}
        fields={[
          { name: "name", label: "Ünvan", required: true },
          { name: "kind", label: "Tür", type: "select", options: options(["Müşteri", "Tedarikçi"]), disabled: !!current },
          { name: "taxNo", label: "Vergi no", type: "number", required: true, full: false },
          { name: "city", label: "Şehir", required: true },
          { name: "termDays", label: "Ödeme vadesi (gün)", type: "number", min: 0, required: true },
          { name: "active", label: "Durum", type: "select", options: ACTIVE_OPTIONS },
        ]}
        initial={current ? { ...current, termDays: String(current.termDays), active: String(current.active) } : { termDays: "30", active: "true" }}
        success="İş ortağı kaydedildi."
        onSubmit={(v) =>
          savePartner({ id: current?.id, name: v.name.trim(), kind: v.kind as Partner["kind"], taxNo: v.taxNo, city: v.city.trim(), termDays: Number(v.termDays), active: v.active === "true" })
        }
      />
    </>
  );
}
