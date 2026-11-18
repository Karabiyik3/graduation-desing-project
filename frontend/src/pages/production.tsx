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
  const outputs = db.products.filter((p) => p.type === "Mamul" && p.active);
  const materials = db.products.filter((p) => p.type === "Hammadde" && p.active);
  const [productId, setProductId] = useState(outputs[0]?.id ?? "");
  const [outputQty, setOutputQty] = useState("1");
  const [rows, setRows] = useState([{ productId: materials[0]?.id ?? "", qty: "1" }]);
  const { error, submit } = useSubmit(onClose);
  const patch = (index: number, change: Partial<(typeof rows)[number]>) => setRows(rows.map((r, i) => (i === index ? { ...r, ...change } : r)));

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(() => saveBom(productId, Number(outputQty), rows.map((r) => ({ productId: r.productId, qty: Number(r.qty) }))), "Reçete kaydedildi.");
  }

  return (
    <Modal open onClose={onClose} title="Yeni reçete sürümü" description="Eski sürüm korunur, tamamlanmış emirler kendi sürümüne bağlı kalır.">
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="grid grid-cols-[1fr_96px] gap-3">
          <div className="space-y-1">
            <Label htmlFor="bom-product" className="text-xs">Mamul</Label>
            <Select id="bom-product" value={productId} onChange={(e) => setProductId(e.target.value)}>
              {outputs.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
            </Select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="bom-output" className="text-xs">Çıktı</Label>
            <Input id="bom-output" type="number" min="0" step="any" required value={outputQty} onChange={(e) => setOutputQty(e.target.value)} />
          </div>
        </div>
        <fieldset className="space-y-1.5">
          <legend className="mb-1 text-xs font-medium">Bileşenler</legend>
          {rows.map((row, index) => (
            <div key={index} className="grid grid-cols-[1fr_80px_32px] gap-1.5">
              <Select aria-label="Bileşen" value={row.productId} onChange={(e) => patch(index, { productId: e.target.value })}>
                {materials.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
              </Select>
              <Input aria-label="Miktar" type="number" min="0" step="any" required value={row.qty} onChange={(e) => patch(index, { qty: e.target.value })} />
              <Button variant="ghost" size="icon" className="size-8" aria-label="Satırı sil" disabled={rows.length === 1} onClick={() => setRows(rows.filter((_, i) => i !== index))}><Trash2 /></Button>
            </div>
          ))}
          <Button variant="ghost" size="sm" onClick={() => setRows([...rows, { productId: materials[0]?.id ?? "", qty: "1" }])}><Plus />Bileşen ekle</Button>
        </fieldset>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Reçeteyi kaydet" />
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
    { header: "Mamul", cell: (o) => <span className="font-medium">{productName(db, o.productId)}</span> },
    { header: "Miktar", align: "right", mono: true, cell: (o) => qty(o.qty) },
    { header: "Tarih", cell: (o) => date(o.date), mono: true, sort: (o) => o.date, optional: true },
    { header: "Malzeme", cell: (o) => (o.status === "Tamamlandı" ? "—" : requirements(db, o).some((r) => r.shortage > 0) ? <Badge tone="bad">Eksik var</Badge> : <Badge tone="ok">Yeterli</Badge>) },
    { header: "Durum", cell: (o) => <StatusBadge status={o.status} /> },
  ];
  const bomColumns: Column<Bom>[] = [
    { header: "Reçete", cell: (b) => b.id, mono: true },
    { header: "Mamul", cell: (b) => <span className="font-medium">{productName(db, b.productId)}</span> },
    { header: "Sürüm", cell: (b) => `v${b.version}`, mono: true },
    { header: "Bileşenler", cell: (b) => b.components.map((c) => `${productName(db, c.productId)} × ${qty(c.qty)}`).join(", ") },
    { header: "Durum", cell: (b) => <StatusBadge status={b.active ? "Aktif" : "Pasif"} /> },
  ];
  type ReportRow = { key: string; order: string; productId: string; planned: number; actual: number; unitCost: number };
  const report: ReportRow[] = completed.flatMap((o) => o.result!.consumption.map((c) => ({ ...c, order: o.id, key: `${o.id}${c.productId}` })));
  const reportColumns: Column<ReportRow>[] = [
    { header: "Emir", cell: (r) => r.order, mono: true },
    { header: "Malzeme", cell: (r) => <span className="font-medium">{productName(db, r.productId)}</span> },
    { header: "Planlanan", align: "right", mono: true, cell: (r) => qty(r.planned) },
    { header: "Gerçek", align: "right", mono: true, cell: (r) => qty(r.actual) },
    { header: "Fark", align: "right", mono: true, cell: (r) => qty(round4(r.actual - r.planned)) },
    { header: "Fark maliyeti", align: "right", mono: true, cell: (r) => money((r.actual - r.planned) * r.unitCost) },
  ];

  return (
    <>
      <PageHeader
        title="Üretim"
        description="Planlama stok tüketmez, malzeme tamamlamada düşer."
        actions={
          writable && (
            <>
              <Button variant="outline" onClick={() => setDialog("bom")}>Yeni reçete</Button>
              <Button onClick={() => setDialog("order")}><Plus />Üretim emri</Button>
            </>
          )
        }
      />
      <Tabs value={tab} onChange={setTab} tabs={[{ id: "orders", label: "Emirler" }, { id: "boms", label: "Reçeteler" }, { id: "report", label: "Tüketim ve fire" }]} />
      <Card>
        {tab === "orders" && <DataTable caption="Üretim emirleri" columns={orderColumns} rows={db.productionOrders} rowKey={(o) => o.id} onRowClick={(o) => navigate(`/production/${o.id}`)} />}
        {tab === "boms" && <DataTable caption="Reçeteler" columns={bomColumns} rows={db.boms} rowKey={(b) => b.id} />}
        {tab === "report" && <DataTable caption="Tüketim raporu" columns={reportColumns} rows={report} rowKey={(r) => r.key} emptyTitle="Tamamlanmış emir yok" />}
      </Card>
      {dialog === "bom" && <BomDialog onClose={() => setDialog(null)} />}
      <FormDialog
        open={dialog === "order"}
        onClose={() => setDialog(null)}
        title="Yeni üretim emri"
        fields={[
          { name: "bomId", label: "Reçete", type: "select", full: true, options: db.boms.filter((b) => b.active).map((b) => ({ value: b.id, label: `${productName(db, b.productId)} · v${b.version}` })) },
          { name: "warehouseId", label: "Üretim deposu", type: "select", options: db.warehouses.filter((w) => w.active).map((w) => ({ value: w.id, label: w.name })) },
          { name: "qty", label: "Miktar", type: "number", min: 0, required: true },
        ]}
        initial={{ warehouseId: "DEP-URT" }}
        submitLabel="Emri oluştur"
        success="Üretim emri oluşturuldu."
        onSubmit={(v) => navigate(`/production/${createProductionOrder(v.bomId, Number(v.qty), v.warehouseId)}`)}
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
      "Üretim tamamlandı. Stok ve muhasebe birlikte güncellendi.",
    );
  }

  return (
    <Modal open onClose={onClose} title={`Üretimi tamamla · ${order.id}`} description={`Sağlam ve fire toplamı ${qty(order.qty)} olmalı.`}>
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="grid grid-cols-2 gap-3">
          <div className="space-y-1">
            <Label htmlFor="good" className="text-xs">Sağlam çıktı</Label>
            <Input id="good" type="number" min="0" step="any" required value={good} onChange={(e) => setGood(e.target.value)} />
          </div>
          <div className="space-y-1">
            <Label htmlFor="rejected" className="text-xs">Fire</Label>
            <Input id="rejected" type="number" min="0" step="any" required value={rejected} onChange={(e) => setRejected(e.target.value)} />
          </div>
        </div>
        <fieldset className="space-y-2">
          <legend className="mb-1 text-xs font-medium">Gerçek tüketim</legend>
          {rows.map((row) => (
            <div key={row.productId} className="grid grid-cols-[1fr_96px] items-center gap-3">
              <Label htmlFor={row.productId} className="block text-[13px] font-normal">
                {productName(db, row.productId)}
                <span className="block text-xs text-muted-foreground">Plan {qty(row.required)} · Depoda {qty(row.available)}</span>
              </Label>
              <Input id={row.productId} type="number" min="0" step="any" required value={actuals[row.productId] ?? ""} onChange={(e) => setActuals({ ...actuals, [row.productId]: e.target.value })} />
            </div>
          ))}
        </fieldset>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Tamamla" />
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
  if (!order) return <EmptyState title="Üretim emri bulunamadı" />;
  const bom = db.boms.find((b) => b.id === order.bomId);
  const rows = requirements(db, order);
  const shortage = rows.some((r) => r.shortage > 0);
  const result = order.result;
  type Row = (typeof rows)[number];
  const columns: Column<Row>[] = [
    { header: "Malzeme", cell: (r) => <span className="font-medium">{productName(db, r.productId)}</span> },
    { header: "Gereken", align: "right", mono: true, cell: (r) => qty(r.required) },
    { header: "Depoda", align: "right", mono: true, cell: (r) => qty(r.available) },
    { header: "Eksik", align: "right", mono: true, cell: (r) => (r.shortage ? <span className="text-bad">{qty(r.shortage)}</span> : "—") },
    { header: "Plan maliyeti", align: "right", mono: true, cell: (r) => money(r.plannedCost) },
  ];
  type Consumption = NonNullable<ProductionOrder["result"]>["consumption"][number];
  const resultColumns: Column<Consumption>[] = [
    { header: "Malzeme", cell: (c) => <span className="font-medium">{productName(db, c.productId)}</span> },
    { header: "Planlanan", align: "right", mono: true, cell: (c) => qty(c.planned) },
    { header: "Gerçek", align: "right", mono: true, cell: (c) => qty(c.actual) },
    { header: "Birim maliyet", align: "right", mono: true, cell: (c) => money(c.unitCost) },
    { header: "Tutar", align: "right", mono: true, cell: (c) => money(c.actual * c.unitCost) },
  ];
  return (
    <>
      <PageHeader
        back={<Link to="/production" className="mb-2 inline-flex items-center gap-1 text-xs text-muted-foreground hover:text-foreground"><ArrowLeft className="size-3.5" />Üretim</Link>}
        title={<span className="flex items-center gap-2.5">{order.id}<StatusBadge status={order.status} /></span>}
        description={productName(db, order.productId)}
        actions={order.status === "Planlandı" && can("production.write") && <Button disabled={shortage} title={shortage ? "Eksik malzeme var" : undefined} onClick={() => setCompleting(true)}>Üretimi tamamla</Button>}
      />
      <div className="space-y-4">
        <Card>
          <DefinitionList
            items={[
              ["Emir miktarı", <span className="num">{qty(order.qty)}</span>],
              ["Reçete", bom ? `${bom.id} · v${bom.version}` : order.bomId],
              ["Depo", warehouseName(db, order.warehouseId)],
              ["Tarih", date(order.date)],
              ...(result
                ? ([
                    ["Sağlam / fire", <span className="num">{qty(result.good)} / {qty(result.rejected)}</span>],
                    ["Malzeme maliyeti", <span className="num">{money(result.materialCost)}</span>],
                    ["Parti birim maliyeti", <span className="num">{money(result.unitCost)}</span>],
                    ["Tamamlanma", date(result.date)],
                  ] as [string, React.ReactNode][])
                : []),
            ]}
          />
        </Card>
        {result ? (
          <Card>
            <CardHeader title="Gerçekleşen tüketim" />
            <DataTable caption="Gerçekleşen tüketim" columns={resultColumns} rows={result.consumption} rowKey={(c) => c.productId} />
          </Card>
        ) : (
          <Card>
            <CardHeader title="Malzeme ihtiyacı" description={shortage ? "Eksikler giderilmeden üretim tamamlanamaz." : "Tüm malzemeler depoda mevcut."} />
            <DataTable caption="Malzeme ihtiyacı" columns={columns} rows={rows} rowKey={(r) => r.productId} />
          </Card>
        )}
      </div>
      {completing && <CompleteDialog order={order} onClose={() => setCompleting(false)} />}
    </>
  );
}
