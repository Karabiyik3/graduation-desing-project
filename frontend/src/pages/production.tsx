import { useState, type FormEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { ArrowLeft, Plus, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { FormDialog, Modal, ModalFooter } from "@/components/ui/dialogs";
import { Input, Select } from "@/components/ui/input";
import { Badge, DefinitionList, EmptyState, ErrorNote, PageHeader, StatusBadge, Tabs, useSubmit, useTab } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import { productName, requirements, warehouseName } from "@/data/selectors";
import { completeProduction, createProductionOrder, saveBom, useDb } from "@/data/store";
import type { Bom, ProductionOrder } from "@/data/types";
import { useActor } from "@/hooks/use-auth";
import { date, money, qty, round4 } from "@/lib/format";

function BomDialog({ onClose }: { onClose: () => void }) {
  const db = useDb();
  const outputs = db.products.filter((p) => p.type === "Finished Good" && p.active);
  const materials = db.products.filter((p) => p.type === "Raw Material" && p.active);
  const [productId, setProductId] = useState(outputs[0]?.id ?? "");
  const [outputQty, setOutputQty] = useState("1");
  const [rows, setRows] = useState([{ productId: materials[0]?.id ?? "", qty: "1" }]);
  const { error, submit } = useSubmit(onClose);
  const patch = (index: number, change: Partial<(typeof rows)[number]>) => setRows(rows.map((r, i) => (i === index ? { ...r, ...change } : r)));

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(() => saveBom(productId, Number(outputQty), rows.map((r) => ({ productId: r.productId, qty: Number(r.qty) }))), "Recipe saved.");
  }

  return (
    <Modal open onClose={onClose} title="New recipe version" description="The old version is kept; completed orders stay linked to their own version.">
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="grid grid-cols-[1fr_96px] gap-3">
          <div className="space-y-1">
            <Label htmlFor="bom-product" className="text-xs">Finished good</Label>
            <Select id="bom-product" value={productId} onChange={(e) => setProductId(e.target.value)}>
              {outputs.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
            </Select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="bom-output" className="text-xs">Output</Label>
            <Input id="bom-output" type="number" min="0" step="any" required value={outputQty} onChange={(e) => setOutputQty(e.target.value)} />
          </div>
        </div>
        <fieldset className="space-y-1.5">
          <legend className="mb-1 text-xs font-medium">Components</legend>
          {rows.map((row, index) => (
            <div key={index} className="grid grid-cols-[1fr_80px_32px] gap-1.5">
              <Select aria-label="Component" value={row.productId} onChange={(e) => patch(index, { productId: e.target.value })}>
                {materials.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
              </Select>
              <Input aria-label="Quantity" type="number" min="0" step="any" required value={row.qty} onChange={(e) => patch(index, { qty: e.target.value })} />
              <Button variant="ghost" size="icon" className="size-8" aria-label="Remove row" disabled={rows.length === 1} onClick={() => setRows(rows.filter((_, i) => i !== index))}><Trash2 /></Button>
            </div>
          ))}
          <Button variant="ghost" size="sm" onClick={() => setRows([...rows, { productId: materials[0]?.id ?? "", qty: "1" }])}><Plus />Add component</Button>
        </fieldset>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Save recipe" />
      </form>
    </Modal>
  );
}

export function ProductionPage() {
  const db = useDb();
  const { can } = useActor();
  const navigate = useNavigate();
  const [tab, setTab] = useTab("orders");
  const [dialog, setDialog] = useState<"order" | "bom" | null>(null);
  const writable = can("production.write");
  const completed = db.productionOrders.filter((o) => o.result);

  const orderColumns: Column<ProductionOrder>[] = [
    { header: "No", cell: (o) => o.id, mono: true, sort: (o) => o.id },
    { header: "Finished Good", cell: (o) => <span className="font-medium">{productName(db, o.productId)}</span> },
    { header: "Quantity", align: "right", mono: true, cell: (o) => qty(o.qty) },
    { header: "Date", cell: (o) => date(o.date), mono: true, sort: (o) => o.date, optional: true },
    { header: "Materials", cell: (o) => (o.status === "Completed" ? "—" : requirements(db, o).some((r) => r.shortage > 0) ? <Badge tone="bad">Shortage</Badge> : <Badge tone="ok">Sufficient</Badge>) },
    { header: "Status", cell: (o) => <StatusBadge status={o.status} /> },
  ];
  const bomColumns: Column<Bom>[] = [
    { header: "Recipe", cell: (b) => b.id, mono: true },
    { header: "Finished Good", cell: (b) => <span className="font-medium">{productName(db, b.productId)}</span> },
    { header: "Version", cell: (b) => `v${b.version}`, mono: true },
    { header: "Components", cell: (b) => b.components.map((c) => `${productName(db, c.productId)} × ${qty(c.qty)}`).join(", ") },
    { header: "Status", cell: (b) => <StatusBadge status={b.active ? "Active" : "Inactive"} /> },
  ];
  type ReportRow = { key: string; order: string; productId: string; planned: number; actual: number; unitCost: number };
  const report: ReportRow[] = completed.flatMap((o) => o.result!.consumption.map((c) => ({ ...c, order: o.id, key: `${o.id}${c.productId}` })));
  const reportColumns: Column<ReportRow>[] = [
    { header: "Order", cell: (r) => r.order, mono: true },
    { header: "Material", cell: (r) => <span className="font-medium">{productName(db, r.productId)}</span> },
    { header: "Planned", align: "right", mono: true, cell: (r) => qty(r.planned) },
    { header: "Actual", align: "right", mono: true, cell: (r) => qty(r.actual) },
    { header: "Variance", align: "right", mono: true, cell: (r) => qty(round4(r.actual - r.planned)) },
    { header: "Variance cost", align: "right", mono: true, cell: (r) => money((r.actual - r.planned) * r.unitCost) },
  ];

  return (
    <>
      <PageHeader
        title="Production"
        description="Planning does not consume stock; materials are deducted on completion."
        actions={
          writable && (
            <>
              <Button variant="outline" onClick={() => setDialog("bom")}>New recipe</Button>
              <Button onClick={() => setDialog("order")}><Plus />Production order</Button>
            </>
          )
        }
      />
      <Tabs value={tab} onChange={setTab} tabs={[{ id: "orders", label: "Orders" }, { id: "boms", label: "Recipes" }, { id: "report", label: "Consumption & scrap" }]} />
      <Card>
        {tab === "orders" && <DataTable caption="Production orders" columns={orderColumns} rows={db.productionOrders} rowKey={(o) => o.id} onRowClick={(o) => navigate(`/production/${o.id}`)} />}
        {tab === "boms" && <DataTable caption="Recipes" columns={bomColumns} rows={db.boms} rowKey={(b) => b.id} />}
        {tab === "report" && <DataTable caption="Consumption report" columns={reportColumns} rows={report} rowKey={(r) => r.key} emptyTitle="No completed orders" />}
      </Card>
      {dialog === "bom" && <BomDialog onClose={() => setDialog(null)} />}
      <FormDialog
        open={dialog === "order"}
        onClose={() => setDialog(null)}
        title="New production order"
        fields={[
          { name: "bomId", label: "Recipe", type: "select", full: true, options: db.boms.filter((b) => b.active).map((b) => ({ value: b.id, label: `${productName(db, b.productId)} · v${b.version}` })) },
          { name: "warehouseId", label: "Production warehouse", type: "select", options: db.warehouses.filter((w) => w.active).map((w) => ({ value: w.id, label: w.name })) },
          { name: "qty", label: "Quantity", type: "number", min: 0, required: true },
        ]}
        initial={{ warehouseId: db.warehouses.some((w) => w.id === "DEP-URT") ? "DEP-URT" : (db.warehouses.find((w) => w.active)?.id ?? "") }}
        submitLabel="Create order"
        success="Production order created."
        onSubmit={(v) => Promise.resolve(createProductionOrder(v.bomId, Number(v.qty), v.warehouseId)).then((id) => navigate(`/production/${id}`))}
      />
    </>
  );
}

function CompleteDialog({ order, onClose }: { order: ProductionOrder; onClose: () => void }) {
  const db = useDb();
  const rows = requirements(db, order);
  const [good, setGood] = useState(String(order.qty));
  const [rejected, setRejected] = useState("0");
  const [actuals, setActuals] = useState<Record<string, string>>(() => Object.fromEntries(rows.map((r) => [r.productId, String(r.required)])));
  const { error, submit } = useSubmit(onClose);

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(
      () => completeProduction(order.id, Number(good), Number(rejected), Object.fromEntries(Object.entries(actuals).map(([k, v]) => [k, Number(v)]))),
      "Production completed. Stock and accounting were updated together.",
    );
  }

  return (
    <Modal open onClose={onClose} title={`Complete production · ${order.id}`} description={`Good output plus scrap must equal ${qty(order.qty)}.`}>
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="grid grid-cols-2 gap-3">
          <div className="space-y-1">
            <Label htmlFor="good" className="text-xs">Good output</Label>
            <Input id="good" type="number" min="0" step="any" required value={good} onChange={(e) => setGood(e.target.value)} />
          </div>
          <div className="space-y-1">
            <Label htmlFor="rejected" className="text-xs">Scrap</Label>
            <Input id="rejected" type="number" min="0" step="any" required value={rejected} onChange={(e) => setRejected(e.target.value)} />
          </div>
        </div>
        <fieldset className="space-y-2">
          <legend className="mb-1 text-xs font-medium">Actual consumption</legend>
          {rows.map((row) => (
            <div key={row.productId} className="grid grid-cols-[1fr_96px] items-center gap-3">
              <Label htmlFor={row.productId} className="block text-[13px] font-normal">
                {productName(db, row.productId)}
                <span className="block text-xs text-muted-foreground">Planned {qty(row.required)} · In stock {qty(row.available)}</span>
              </Label>
              <Input id={row.productId} type="number" min="0" step="any" required value={actuals[row.productId] ?? ""} onChange={(e) => setActuals({ ...actuals, [row.productId]: e.target.value })} />
            </div>
          ))}
        </fieldset>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Complete" />
      </form>
    </Modal>
  );
}

export function ProductionDetailPage() {
  const { id } = useParams();
  const db = useDb();
  const { can } = useActor();
  const [completing, setCompleting] = useState(false);
  const order = db.productionOrders.find((o) => o.id === id);
  if (!order) return <EmptyState title="Production order not found" />;
  const bom = db.boms.find((b) => b.id === order.bomId);
  const rows = requirements(db, order);
  const shortage = rows.some((r) => r.shortage > 0);
  const result = order.result;
  type Row = (typeof rows)[number];
  const columns: Column<Row>[] = [
    { header: "Material", cell: (r) => <span className="font-medium">{productName(db, r.productId)}</span> },
    { header: "Required", align: "right", mono: true, cell: (r) => qty(r.required) },
    { header: "In stock", align: "right", mono: true, cell: (r) => qty(r.available) },
    { header: "Shortage", align: "right", mono: true, cell: (r) => (r.shortage ? <span className="text-bad">{qty(r.shortage)}</span> : "—") },
    { header: "Planned cost", align: "right", mono: true, cell: (r) => money(r.plannedCost) },
  ];
  type Consumption = NonNullable<ProductionOrder["result"]>["consumption"][number];
  const resultColumns: Column<Consumption>[] = [
    { header: "Material", cell: (c) => <span className="font-medium">{productName(db, c.productId)}</span> },
    { header: "Planned", align: "right", mono: true, cell: (c) => qty(c.planned) },
    { header: "Actual", align: "right", mono: true, cell: (c) => qty(c.actual) },
    { header: "Unit cost", align: "right", mono: true, cell: (c) => money(c.unitCost) },
    { header: "Amount", align: "right", mono: true, cell: (c) => money(c.actual * c.unitCost) },
  ];
  return (
    <>
      <PageHeader
        back={<Link to="/production" className="mb-2 inline-flex items-center gap-1 text-xs text-muted-foreground hover:text-foreground print:hidden"><ArrowLeft className="size-3.5" />Production</Link>}
        title={<span className="flex items-center gap-2.5">{order.id}<StatusBadge status={order.status} /></span>}
        description={productName(db, order.productId)}
        actions={order.status === "Planned" && can("production.write") && <Button disabled={shortage} title={shortage ? "Materials are short" : undefined} onClick={() => setCompleting(true)}>Complete production</Button>}
      />
      <div className="space-y-4">
        <Card>
          <DefinitionList
            items={[
              ["Order quantity", <span className="num">{qty(order.qty)}</span>],
              ["Recipe", bom ? `${bom.id} · v${bom.version}` : order.bomId],
              ["Warehouse", warehouseName(db, order.warehouseId)],
              ["Date", date(order.date)],
              ...(result
                ? ([
                    ["Good / scrap", <span className="num">{qty(result.good)} / {qty(result.rejected)}</span>],
                    ["Material cost", <span className="num">{money(result.materialCost)}</span>],
                    ["Batch unit cost", <span className="num">{money(result.unitCost)}</span>],
                    ["Completed on", date(result.date)],
                  ] as [string, React.ReactNode][])
                : []),
            ]}
          />
        </Card>
        {result ? (
          <Card>
            <CardHeader title="Actual consumption" />
            <DataTable caption="Actual consumption" columns={resultColumns} rows={result.consumption} rowKey={(c) => c.productId} />
          </Card>
        ) : (
          <Card>
            <CardHeader title="Material requirements" description={shortage ? "Production cannot be completed until shortages are resolved." : "All materials are in stock."} />
            <DataTable caption="Material requirements" columns={columns} rows={rows} rowKey={(r) => r.productId} />
          </Card>
        )}
      </div>
      {completing && <CompleteDialog order={order} onClose={() => setCompleting(false)} />}
    </>
  );
}
