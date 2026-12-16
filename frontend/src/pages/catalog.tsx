import { useState } from "react";
import { useNavigate } from "react-router-dom";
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
import { money, plural, qty } from "@/lib/format";

const ACTIVE_OPTIONS = [
  { value: "true", label: "Active" },
  { value: "false", label: "Inactive" },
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
    { header: "Code", cell: (p) => p.id, mono: true, sort: (p) => p.id },
    { header: "Product", cell: (p) => <span className="font-medium">{p.name}</span>, sort: (p) => p.name },
    { header: "Type", cell: (p) => <Badge>{p.type}</Badge>, sort: (p) => p.type, optional: true },
    { header: "Stock", align: "right", mono: true, cell: (p) => `${qty(onHand(db, p.id))} ${p.unit}`, sort: (p) => onHand(db, p.id) },
    { header: "Reorder level", align: "right", mono: true, cell: (p) => qty(p.reorderLevel), optional: true },
    { header: "Sale price", align: "right", mono: true, cell: (p) => (p.salePrice ? money(p.salePrice) : "—"), optional: true },
    { header: "Bin", cell: (p) => p.binLocation || "—", mono: true, optional: true },
    { header: "Purchase unit", cell: (p) => (p.purchaseUnit ? `1 ${p.purchaseUnit} = ${qty(p.purchaseFactor ?? 1)} ${p.unit}` : "—"), optional: true },
    { header: "Status", cell: (p) => <StatusBadge status={p.active ? "Active" : "Inactive"} /> },
  ];
  const warehouseColumns: Column<Warehouse>[] = [
    { header: "Code", cell: (w) => w.id, mono: true },
    { header: "Warehouse", cell: (w) => <span className="font-medium">{w.name}</span> },
    { header: "City", cell: (w) => w.city },
    { header: "Status", cell: (w) => <StatusBadge status={w.active ? "Active" : "Inactive"} /> },
  ];

  const isNewProduct = product === "new";
  const editProduct = product && product !== "new" ? product : null;
  const productFields: Field[] = [
    { name: "id", label: "Product code", required: true, disabled: !isNewProduct },
    { name: "name", label: "Product name", required: true },
    { name: "type", label: "Type", type: "select", options: options(["Raw Material", "Finished Good", "Trading Good"]) },
    { name: "unit", label: "Unit", type: "select", options: options(["pcs", "pack", "m", "kg", "L"]) },
    { name: "reorderLevel", label: "Reorder level", type: "number", min: 0, required: true },
    { name: "salePrice", label: "Sale price (₺)", type: "number", min: 0, required: true },
    { name: "binLocation", label: "Bin location (e.g. A-01-3)" },
    { name: "purchaseUnit", label: "Purchase unit (e.g. box)" },
    { name: "purchaseFactor", label: "Stock units per purchase unit", type: "number", min: 0.0001 },
    { name: "active", label: "Status", type: "select", options: ACTIVE_OPTIONS, full: true },
  ];
  const isNewWarehouse = warehouse === "new";
  const editWarehouse = warehouse && warehouse !== "new" ? warehouse : null;

  return (
    <>
      <PageHeader
        title="Products & warehouses"
        description="Master data that stock movements are based on."
        actions={
          writable && (
            <Button onClick={() => (tab === "products" ? setProduct("new") : setWarehouse("new"))}>
              <Plus />
              {tab === "products" ? "New product" : "New warehouse"}
            </Button>
          )
        }
      />
      <Tabs
        value={tab}
        onChange={setTab}
        tabs={[
          { id: "products", label: "Products", count: db.products.length },
          { id: "warehouses", label: "Warehouses", count: db.warehouses.length },
        ]}
      />
      <Card>
        {tab === "products" ? (
          <DataTable caption="Products" columns={productColumns} rows={db.products} rowKey={(p) => p.id} search={(p) => `${p.id} ${p.name}`} searchPlaceholder="Search code or name" onRowClick={writable ? setProduct : undefined} />
        ) : (
          <DataTable caption="Warehouses" columns={warehouseColumns} rows={db.warehouses} rowKey={(w) => w.id} onRowClick={writable ? setWarehouse : undefined} />
        )}
      </Card>

      <FormDialog
        open={!!product}
        onClose={() => setProduct(null)}
        title={isNewProduct ? "New product" : "Edit product"}
        fields={productFields}
        initial={
          editProduct
            ? {
                id: editProduct.id, name: editProduct.name, type: editProduct.type, unit: editProduct.unit, reorderLevel: String(editProduct.reorderLevel), salePrice: String(editProduct.salePrice),
                active: String(editProduct.active), binLocation: editProduct.binLocation ?? "", purchaseUnit: editProduct.purchaseUnit ?? "", purchaseFactor: String(editProduct.purchaseFactor ?? 1),
              }
            : { active: "true", salePrice: "0", reorderLevel: "0", purchaseFactor: "1" }
        }
        success="Product saved."
        onSubmit={(v) =>
          saveProduct(
            {
              id: v.id.trim(), name: v.name.trim(), type: v.type as ProductType, unit: v.unit, reorderLevel: Number(v.reorderLevel), salePrice: Number(v.salePrice), active: v.active === "true",
              binLocation: v.binLocation?.trim() || undefined, purchaseUnit: v.purchaseUnit?.trim() || undefined, purchaseFactor: v.purchaseUnit?.trim() ? Number(v.purchaseFactor) || 1 : 1,
            },
            isNewProduct,
          )
        }
      />
      <FormDialog
        open={!!warehouse}
        onClose={() => setWarehouse(null)}
        title={isNewWarehouse ? "New warehouse" : "Edit warehouse"}
        fields={[
          { name: "id", label: "Warehouse code", required: true, disabled: !isNewWarehouse },
          { name: "name", label: "Warehouse name", required: true },
          { name: "city", label: "City", required: true },
          { name: "active", label: "Status", type: "select", options: ACTIVE_OPTIONS, full: true },
        ]}
        initial={editWarehouse ? { ...editWarehouse, active: String(editWarehouse.active) } : { active: "true" }}
        success="Warehouse saved."
        onSubmit={(v) => saveWarehouse({ id: v.id.trim(), name: v.name.trim(), city: v.city.trim(), active: v.active === "true" }, isNewWarehouse)}
      />
    </>
  );
}

export function PartnersPage() {
  const db = useDb();
  const navigate = useNavigate();
  const { can } = useActor();
  const [kind, setKind] = useState("");
  const [editing, setEditing] = useState<Partner | "new" | null>(null);
  const writable = can("partners.write");
  const current = editing && editing !== "new" ? editing : null;
  const columns: Column<Partner>[] = [
    { header: "Code", cell: (p) => p.id, mono: true, sort: (p) => p.id },
    { header: "Name", cell: (p) => <span className="font-medium">{p.name}</span>, sort: (p) => p.name },
    { header: "Type", cell: (p) => <Badge tone={p.kind === "Customer" ? "info" : "neutral"}>{p.kind}</Badge> },
    { header: "Tax no", cell: (p) => p.taxNo, mono: true, optional: true },
    { header: "City", cell: (p) => p.city, optional: true },
    { header: "Terms", align: "right", mono: true, cell: (p) => plural(p.termDays, "day"), optional: true },
    { header: "Credit limit", align: "right", mono: true, cell: (p) => (p.creditLimit ? money(p.creditLimit) : "—"), optional: true },
    { header: "Discount", align: "right", mono: true, cell: (p) => (p.discountRate ? `${Math.round(p.discountRate * 1000) / 10} %` : "—"), optional: true },
    { header: "Status", cell: (p) => <StatusBadge status={p.active ? "Active" : "Inactive"} /> },
    { header: "Actions", align: "right", cell: (p) => (writable ? <Button size="sm" variant="ghost" onClick={(e) => { e.stopPropagation(); setEditing(p); }}>Edit</Button> : null) },
  ];
  return (
    <>
      <PageHeader
        title="Partners"
        description="Customer and supplier records."
        actions={writable && <Button onClick={() => setEditing("new")}><Plus />New partner</Button>}
      />
      <Card>
        <DataTable
          caption="Partners"
          columns={columns}
          rows={db.partners.filter((p) => !kind || p.kind === kind)}
          rowKey={(p) => p.id}
          search={(p) => `${p.id} ${p.name} ${p.city}`}
          searchPlaceholder="Search name, code or city"
          onRowClick={(p) => navigate(`/partners/${p.id}`)}
          toolbar={
            <Select aria-label="Type" className="w-36" value={kind} onChange={(e) => setKind(e.target.value)}>
              <option value="">All types</option>
              <option>Customer</option>
              <option>Supplier</option>
            </Select>
          }
        />
      </Card>
      <FormDialog
        open={!!editing}
        onClose={() => setEditing(null)}
        title={current ? "Edit partner" : "New partner"}
        fields={[
          { name: "name", label: "Name", required: true },
          { name: "kind", label: "Type", type: "select", options: options(["Customer", "Supplier"]), disabled: !!current },
          { name: "taxNo", label: "Tax no", type: "number", required: true, full: false },
          { name: "city", label: "City", required: true },
          { name: "termDays", label: "Payment terms (days)", type: "number", min: 0, required: true },
          { name: "creditLimit", label: "Credit limit (₺, 0 = none)", type: "number", min: 0 },
          { name: "discountRate", label: "Customer discount (%, max 50)", type: "number", min: 0 },
          { name: "active", label: "Status", type: "select", options: ACTIVE_OPTIONS },
        ]}
        initial={
          current
            ? { name: current.name, kind: current.kind, taxNo: current.taxNo, city: current.city, termDays: String(current.termDays), creditLimit: String(current.creditLimit ?? 0), discountRate: String(Math.round((current.discountRate ?? 0) * 10000) / 100), active: String(current.active) }
            : { termDays: "30", creditLimit: "0", discountRate: "0", active: "true" }
        }
        success="Partner saved."
        onSubmit={(v) =>
          savePartner({ id: current?.id, name: v.name.trim(), kind: v.kind as Partner["kind"], taxNo: v.taxNo, city: v.city.trim(), termDays: Number(v.termDays), creditLimit: Number(v.creditLimit) || 0, discountRate: (Number(v.discountRate) || 0) / 100, active: v.active === "true" })
        }
      />
    </>
  );
}
