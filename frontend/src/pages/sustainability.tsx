import { useState } from "react";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { FormDialog } from "@/components/ui/dialogs";
import { Badge, PageHeader, Stat, StatGrid, StatusBadge, Tabs, useTab } from "@/components/ui/kit";
import { activeObservations, allocatedQty, energyIndicators, type Indicator } from "@/data/selectors";
import { allocateEnergy, recordElectricity, recordTransport, replaceEstimate, today, useDb } from "@/data/store";
import type { EnergyAllocation, EnergyObservation, TransportLeg } from "@/data/types";
import { useActor } from "@/hooks/use-auth";
import { date, qty, round4 } from "@/lib/format";

const optionalNumber = (value: string) => (value === "" ? null : Number(value));

export function SustainabilityPage() {
  const db = useDb();
  const { can } = useActor();
  const [tab, setTab] = useTab("indicators");
  const [dialog, setDialog] = useState<"electricity" | "transport" | null>(null);
  const [allocating, setAllocating] = useState<EnergyObservation | null>(null);
  const [replacing, setReplacing] = useState<EnergyObservation | null>(null);
  const writable = can("energy.write");
  const active = activeObservations(db);
  const sum = (kind: EnergyObservation["kind"], status: EnergyObservation["status"]) =>
    round4(active.filter((o) => o.kind === kind && o.status === status).reduce((s, o) => s + (o.qty ?? 0), 0));
  const unknown = active.filter((o) => o.status === "Unknown").length;
  const shipments = db.orders.filter((o) => o.kind === "sales").flatMap((o) => o.fulfilments.map((f) => f.id));

  const indicatorColumns: Column<Indicator>[] = [
    { header: "Kayıt", cell: (i) => <span className="font-medium">{i.label}</span> },
    { header: "Gösterge", align: "right", mono: true, cell: (i) => (i.ok ? `${qty(i.value)} ${i.unit}` : "—") },
    { header: "Hesap", cell: (i) => (i.ok ? i.formula : i.reason), optional: true },
    { header: "Durum", cell: (i) => (!i.ok ? <Badge tone="warn">Hesaplanamadı</Badge> : <StatusBadge status={i.estimated ? "Estimated" : "Measured"} />) },
  ];
  const observationColumns: Column<EnergyObservation>[] = [
    { header: "No", cell: (o) => o.id, mono: true },
    { header: "Dönem", cell: (o) => o.period, mono: true, sort: (o) => o.period },
    { header: "Kaynak", cell: (o) => <span className="font-medium">{o.source}</span> },
    { header: "Miktar", align: "right", mono: true, cell: (o) => (o.qty === null ? "Bilinmiyor" : `${qty(o.qty)} ${o.unit}`) },
    { header: "Dağıtılan", align: "right", mono: true, cell: (o) => (o.qty === null ? "—" : qty(allocatedQty(db, o.id))), optional: true },
    { header: "Dayanak", cell: (o) => o.basis, optional: true },
    { header: "Durum", cell: (o) => (o.replacedBy ? <Badge>Yerine {o.replacedBy}</Badge> : <StatusBadge status={o.status} />) },
    {
      header: "İşlem",
      align: "right",
      cell: (o) =>
        writable && !o.replacedBy ? (
          <div className="flex justify-end gap-1">
            {o.status !== "Measured" && <Button size="sm" variant="ghost" onClick={() => setReplacing(o)}>Ölçüm gir</Button>}
            {o.qty !== null && <Button size="sm" variant="outline" onClick={() => setAllocating(o)}>Dağıt</Button>}
          </div>
        ) : null,
    },
  ];
  const allocationColumns: Column<EnergyAllocation>[] = [
    { header: "No", cell: (a) => a.id, mono: true },
    { header: "Enerji kaydı", cell: (a) => a.observationId, mono: true },
    { header: "Hedef türü", cell: (a) => a.targetType },
    { header: "Hedef", cell: (a) => a.target, mono: true },
    { header: "Miktar", align: "right", mono: true, cell: (a) => `${qty(a.qty)} ${db.observations.find((o) => o.id === a.observationId)?.unit ?? ""}` },
  ];
  const transportColumns: Column<TransportLeg>[] = [
    { header: "No", cell: (t) => t.id, mono: true },
    { header: "Tarih", cell: (t) => date(t.date), mono: true },
    { header: "Araç", cell: (t) => <span className="font-medium">{t.vehicle}</span> },
    { header: "Güzergâh", cell: (t) => t.route, optional: true },
    { header: "Mesafe", align: "right", mono: true, cell: (t) => `${qty(t.km)} km` },
    { header: "Tüketim", align: "right", mono: true, cell: (t) => `${qty(t.litersPer100)} L/100 km`, optional: true },
    { header: "Tahmini yakıt", align: "right", mono: true, cell: (t) => `${qty((t.km * t.litersPer100) / 100)} L` },
  ];

  const targets = [
    ...db.productionOrders.map((o) => ({ value: `Üretim|${o.id}`, label: `Üretim · ${o.id}` })),
    ...db.warehouses.map((w) => ({ value: `Depo|${w.id}`, label: `Depo · ${w.name}` })),
    ...shipments.map((id) => ({ value: `Sevkiyat|${id}`, label: `Sevkiyat · ${id}` })),
  ];

  return (
    <>
      <PageHeader
        title="Sürdürülebilirlik"
        description="Eksik veri sıfır sayılmaz. Elektrik ve yakıt, belgelenmiş katsayı olmadan toplanmaz."
        actions={
          writable && (
            <>
              <Button variant="outline" onClick={() => setDialog("transport")}>Nakliye kaydı</Button>
              <Button onClick={() => setDialog("electricity")}><Plus />Elektrik kaydı</Button>
            </>
          )
        }
      />
      <StatGrid>
        <Stat label="Ölçülen elektrik" value={`${qty(sum("Elektrik", "Measured"))} kWh`} />
        <Stat label="Tahmini elektrik" value={`${qty(sum("Elektrik", "Estimated"))} kWh`} />
        <Stat label="Tahmini yakıt" value={`${qty(sum("Yakıt", "Estimated"))} L`} hint={`Ölçülen ${qty(sum("Yakıt", "Measured"))} L`} />
        <Stat label="Bilinmeyen kayıt" value={unknown} hint={unknown ? "Toplamlara dahil değil" : undefined} tone={unknown ? "warn" : undefined} />
      </StatGrid>
      <Tabs
        value={tab}
        onChange={setTab}
        tabs={[
          { id: "indicators", label: "Göstergeler" },
          { id: "observations", label: "Enerji kayıtları" },
          { id: "allocations", label: "Dağıtımlar" },
          { id: "transport", label: "Nakliye" },
        ]}
      />
      <Card>
        {tab === "indicators" && <DataTable caption="Enerji göstergeleri" columns={indicatorColumns} rows={energyIndicators(db)} rowKey={(i) => i.target} />}
        {tab === "observations" && <DataTable caption="Enerji kayıtları" columns={observationColumns} rows={db.observations} rowKey={(o) => o.id} />}
        {tab === "allocations" && <DataTable caption="Dağıtımlar" columns={allocationColumns} rows={db.allocations} rowKey={(a) => a.id} />}
        {tab === "transport" && <DataTable caption="Nakliye" columns={transportColumns} rows={db.transportLegs} rowKey={(t) => t.id} />}
      </Card>

      <FormDialog
        open={dialog === "electricity"}
        onClose={() => setDialog(null)}
        title="Elektrik kaydı"
        description="Sayaç veya tahmin girilmezse kayıt Bilinmiyor olarak saklanır."
        fields={[
          { name: "source", label: "Kaynak", required: true },
          { name: "period", label: "Dönem", type: "month", required: true, full: true },
          { name: "meterStart", label: "İlk sayaç", type: "number", min: 0 },
          { name: "meterEnd", label: "Son sayaç", type: "number", min: 0 },
          { name: "estimate", label: "Tahmini kWh", type: "number", min: 0, full: true, hint: "Sayaç değerleri varsa dikkate alınmaz." },
        ]}
        initial={{ period: today().slice(0, 7) }}
        success="Elektrik kaydı eklendi."
        onSubmit={(v) => recordElectricity({ source: v.source.trim(), period: v.period, meterStart: optionalNumber(v.meterStart), meterEnd: optionalNumber(v.meterEnd), estimate: optionalNumber(v.estimate) })}
      />
      <FormDialog
        open={dialog === "transport"}
        onClose={() => setDialog(null)}
        title="Nakliye kaydı"
        description="Yakıt, mesafe × L/100 km ÷ 100 olarak tahmin edilir."
        fields={[
          { name: "vehicle", label: "Araç", required: true },
          { name: "route", label: "Güzergâh", required: true },
          { name: "date", label: "Tarih", type: "date", required: true, full: true },
          { name: "km", label: "Mesafe (km)", type: "number", min: 0, required: true },
          { name: "litersPer100", label: "L/100 km", type: "number", min: 0, required: true },
        ]}
        initial={{ date: today() }}
        success="Nakliye kaydı eklendi."
        onSubmit={(v) => recordTransport({ vehicle: v.vehicle.trim(), route: v.route.trim(), date: v.date, km: Number(v.km), litersPer100: Number(v.litersPer100) })}
      />
      <FormDialog
        open={!!allocating}
        onClose={() => setAllocating(null)}
        title={`Dağıt · ${allocating?.id ?? ""}`}
        description={allocating ? `Kalan ${qty(round4((allocating.qty ?? 0) - allocatedQty(db, allocating.id)))} ${allocating.unit}` : undefined}
        fields={[
          { name: "target", label: "Hedef", type: "select", options: targets, full: true },
          { name: "qty", label: "Miktar", type: "number", min: 0, required: true, full: true },
        ]}
        submitLabel="Dağıt"
        success="Dağıtım kaydedildi."
        onSubmit={(v) => {
          const [type, target] = v.target.split("|");
          return allocating && allocateEnergy(allocating.id, type as EnergyAllocation["targetType"], target, Number(v.qty));
        }}
      />
      <FormDialog
        open={!!replacing}
        onClose={() => setReplacing(null)}
        title={`Gerçek ölçüm · ${replacing?.id ?? ""}`}
        description="Eski kayıt geçmişte kalır, aktif toplamlara yalnızca yeni ölçüm girer."
        fields={[{ name: "qty", label: `Ölçülen miktar (${replacing?.unit ?? ""})`, type: "number", min: 0, required: true, full: true }]}
        success="Ölçüm kaydedildi."
        onSubmit={(v) => replacing && replaceEstimate(replacing.id, Number(v.qty))}
      />
    </>
  );
}
