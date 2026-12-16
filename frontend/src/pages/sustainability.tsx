import { useState } from "react";
import { Plus } from "lucide-react";
import { NarrativePanel } from "@/components/insights";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { apiCapabilities } from "@/data/live";
import { LIVE } from "@/lib/mode";
import { DataTable, type Column } from "@/components/ui/data-table";
import { FormDialog } from "@/components/ui/dialogs";
import { energyTrend, missingEnergyPeriods } from "@/data/reports";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Badge, PageHeader, Stat, StatGrid, StatusBadge, Tabs, useTab } from "@/components/ui/kit";
import { activeObservations, allocatedQty, energyIndicators, type Indicator } from "@/data/selectors";
import { allocateEnergy, recordElectricity, recordTransport, replaceEstimate, today, useDb } from "@/data/store";
import type { EnergyAllocation, EnergyObservation, TransportLeg } from "@/data/types";
import { useActor } from "@/hooks/use-auth";
import { date, qty, round4 } from "@/lib/format";

const optionalNumber = (value: string) => (value === "" ? null : Number(value));

type TrendRow = ReturnType<typeof energyTrend>[number];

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
  const trend = energyTrend(db);
  const missing = missingEnergyPeriods(db, today());
  const unknown = active.filter((o) => o.status === "Unknown").length;
  const shipments = db.orders.filter((o) => o.kind === "sales").flatMap((o) => o.fulfilments.map((f) => f.id));

  const indicatorColumns: Column<Indicator>[] = [
    { header: "Record", cell: (i) => <span className="font-medium">{i.label}</span> },
    { header: "Indicator", align: "right", mono: true, cell: (i) => (i.ok ? `${qty(i.value)} ${i.unit}` : "—") },
    { header: "Calculation", cell: (i) => (i.ok ? i.formula : i.reason), optional: true },
    { header: "Status", cell: (i) => (!i.ok ? <Badge tone="warn">Not calculable</Badge> : <StatusBadge status={i.estimated ? "Estimated" : "Measured"} />) },
  ];
  const observationColumns: Column<EnergyObservation>[] = [
    { header: "No", cell: (o) => o.id, mono: true },
    { header: "Period", cell: (o) => o.period, mono: true, sort: (o) => o.period },
    { header: "Source", cell: (o) => <span className="font-medium">{o.source}</span> },
    { header: "Quantity", align: "right", mono: true, cell: (o) => (o.qty === null ? "Unknown" : `${qty(o.qty)} ${o.unit}`) },
    { header: "Allocated", align: "right", mono: true, cell: (o) => (o.qty === null ? "—" : qty(allocatedQty(db, o.id))), optional: true },
    { header: "Basis", cell: (o) => o.basis, optional: true },
    { header: "Status", cell: (o) => (o.replacedBy ? <Badge>Replaced by {o.replacedBy}</Badge> : <StatusBadge status={o.status} />) },
    {
      header: "Actions",
      align: "right",
      cell: (o) =>
        writable && !o.replacedBy ? (
          <div className="flex justify-end gap-1">
            {o.status !== "Measured" && <Button size="sm" variant="ghost" onClick={() => setReplacing(o)}>Enter measurement</Button>}
            {o.qty !== null && <Button size="sm" variant="outline" onClick={() => setAllocating(o)}>Allocate</Button>}
          </div>
        ) : null,
    },
  ];
  const allocationColumns: Column<EnergyAllocation>[] = [
    { header: "No", cell: (a) => a.id, mono: true },
    { header: "Energy record", cell: (a) => a.observationId, mono: true },
    { header: "Target type", cell: (a) => a.targetType },
    { header: "Target", cell: (a) => a.target, mono: true },
    { header: "Quantity", align: "right", mono: true, cell: (a) => `${qty(a.qty)} ${db.observations.find((o) => o.id === a.observationId)?.unit ?? ""}` },
  ];
  const transportColumns: Column<TransportLeg>[] = [
    { header: "No", cell: (t) => t.id, mono: true },
    { header: "Date", cell: (t) => date(t.date), mono: true },
    { header: "Vehicle", cell: (t) => <span className="font-medium">{t.vehicle}</span> },
    { header: "Route", cell: (t) => t.route, optional: true },
    { header: "Distance", align: "right", mono: true, cell: (t) => `${qty(t.km)} km` },
    { header: "Consumption", align: "right", mono: true, cell: (t) => `${qty(t.litersPer100)} L/100 km`, optional: true },
    { header: "Estimated fuel", align: "right", mono: true, cell: (t) => `${qty((t.km * t.litersPer100) / 100)} L` },
  ];

  const targets = [
    ...db.productionOrders.map((o) => ({ value: `Production|${o.id}`, label: `Production · ${o.id}` })),
    ...db.warehouses.map((w) => ({ value: `Warehouse|${w.id}`, label: `Warehouse · ${w.name}` })),
    ...shipments.map((id) => ({ value: `Shipment|${id}`, label: `Shipment · ${id}` })),
  ];

  return (
    <>
      <PageHeader
        title="Sustainability"
        description="Missing data is never counted as zero. Electricity and fuel are not summed without a documented conversion factor."
        actions={
          writable && (
            <>
              <Button variant="outline" onClick={() => setDialog("transport")}>Transport record</Button>
              <Button onClick={() => setDialog("electricity")}><Plus />Electricity record</Button>
            </>
          )
        }
      />
      <StatGrid>
        <Stat label="Measured electricity" value={`${qty(sum("Electricity", "Measured"))} kWh`} />
        <Stat label="Estimated electricity" value={`${qty(sum("Electricity", "Estimated"))} kWh`} />
        <Stat label="Estimated fuel" value={`${qty(sum("Fuel", "Estimated"))} L`} hint={`Measured ${qty(sum("Fuel", "Measured"))} L`} />
        <Stat label="Unknown records" value={unknown} hint={unknown ? "Not included in totals" : undefined} tone={unknown ? "warn" : undefined} />
      </StatGrid>
      {/* Company-wide explanation needs energy.read; scoped roles keep the table views only. */}
      {LIVE && apiCapabilities().has("energy.read") && (
        <Card className="mb-4">
          <CardHeader title="AI sustainability explainer" description="Explains the last 30 days of indicators from their source records. Unknown data stays unknown." />
          <div className="p-4"><NarrativePanel topic="sustainability" label="Explain indicators" /></div>
        </Card>
      )}
      <Tabs
        value={tab}
        onChange={setTab}
        tabs={[
          { id: "indicators", label: "Indicators" },
          { id: "observations", label: "Energy records" },
          { id: "allocations", label: "Allocations" },
          { id: "transport", label: "Transport" },
          { id: "trend", label: "Monthly trend" },
          { id: "carbon", label: "CO₂e" },
        ]}
      />
      {missing.length > 0 && (
        <p className="mb-3 rounded-md bg-warn-soft px-3 py-2 text-xs text-warn">
          No electricity record for: {missing.map((m) => `${m.source} (${m.period})`).join(", ")}. Enter a meter reading or an estimate; missing months are not counted as zero.
        </p>
      )}
      <Card>
        {tab === "indicators" && <DataTable caption="Energy indicators" columns={indicatorColumns} rows={energyIndicators(db)} rowKey={(i) => i.target} />}
        {tab === "observations" && <DataTable caption="Energy records" columns={observationColumns} rows={db.observations} rowKey={(o) => o.id} />}
        {tab === "allocations" && <DataTable caption="Allocations" columns={allocationColumns} rows={db.allocations} rowKey={(a) => a.id} />}
        {tab === "trend" && (
          <DataTable<TrendRow>
            caption="Monthly energy"
            columns={[
              { header: "Period", cell: (r) => r.period, mono: true, sort: (r) => r.period },
              { header: "Electricity", align: "right", mono: true, cell: (r) => `${qty(r.electricity)} kWh`, text: (r) => r.electricity },
              { header: "Fuel", align: "right", mono: true, cell: (r) => `${qty(r.fuel)} L`, text: (r) => r.fuel },
              { header: "Unknown records", align: "right", mono: true, cell: (r) => (r.unknown ? <span className="text-warn">{r.unknown}</span> : "—"), text: (r) => r.unknown },
              { header: "Electricity", cell: (r) => <Bar value={r.electricity} max={Math.max(...trend.map((t) => t.electricity), 1)} />, text: () => "" },
            ]}
            rows={trend}
            rowKey={(r) => r.period}
          />
        )}
        {tab === "carbon" && <CarbonTab />}
        {tab === "transport" && <DataTable caption="Transport" columns={transportColumns} rows={db.transportLegs} rowKey={(t) => t.id} />}
      </Card>

      <FormDialog
        open={dialog === "electricity"}
        onClose={() => setDialog(null)}
        title="Electricity record"
        description="If neither a meter reading nor an estimate is entered, the record is stored as Unknown."
        fields={[
          { name: "source", label: "Source", required: true },
          { name: "period", label: "Period", type: "month", required: true, full: true },
          { name: "meterStart", label: "Meter start", type: "number", min: 0 },
          { name: "meterEnd", label: "Meter end", type: "number", min: 0 },
          { name: "estimate", label: "Estimated kWh", type: "number", min: 0, full: true, hint: "Ignored when meter readings are given." },
        ]}
        initial={{ period: today().slice(0, 7) }}
        success="Electricity record added."
        onSubmit={(v) => recordElectricity({ source: v.source.trim(), period: v.period, meterStart: optionalNumber(v.meterStart), meterEnd: optionalNumber(v.meterEnd), estimate: optionalNumber(v.estimate) })}
      />
      <FormDialog
        open={dialog === "transport"}
        onClose={() => setDialog(null)}
        title="Transport record"
        description="Fuel is estimated as distance × L/100 km ÷ 100."
        fields={[
          { name: "vehicle", label: "Vehicle", required: true },
          { name: "route", label: "Route", required: true },
          { name: "date", label: "Date", type: "date", required: true, full: true },
          { name: "km", label: "Distance (km)", type: "number", min: 0, required: true },
          { name: "litersPer100", label: "L/100 km", type: "number", min: 0, required: true },
        ]}
        initial={{ date: today() }}
        success="Transport record added."
        onSubmit={(v) => recordTransport({ vehicle: v.vehicle.trim(), route: v.route.trim(), date: v.date, km: Number(v.km), litersPer100: Number(v.litersPer100) })}
      />
      <FormDialog
        open={!!allocating}
        onClose={() => setAllocating(null)}
        title={`Allocate · ${allocating?.id ?? ""}`}
        description={allocating ? `Remaining ${qty(round4((allocating.qty ?? 0) - allocatedQty(db, allocating.id)))} ${allocating.unit}` : undefined}
        fields={[
          { name: "target", label: "Target", type: "select", options: targets, full: true },
          { name: "qty", label: "Quantity", type: "number", min: 0, required: true, full: true },
        ]}
        submitLabel="Allocate"
        success="Allocation saved."
        onSubmit={(v) => {
          const [type, target] = v.target.split("|");
          return allocating && allocateEnergy(allocating.id, type as EnergyAllocation["targetType"], target, Number(v.qty));
        }}
      />
      <FormDialog
        open={!!replacing}
        onClose={() => setReplacing(null)}
        title={`Actual measurement · ${replacing?.id ?? ""}`}
        description="The old record stays in history; only the new measurement counts towards active totals."
        fields={[{ name: "qty", label: `Measured quantity (${replacing?.unit ?? ""})`, type: "number", min: 0, required: true, full: true }]}
        success="Measurement saved."
        onSubmit={(v) => replacing && replaceEstimate(replacing.id, Number(v.qty))}
      />
    </>
  );
}

function Bar({ value, max }: { value: number; max: number }) {
  return <span className="block h-2 w-32 rounded-sm bg-muted" aria-hidden><span className="block h-2 rounded-sm bg-primary" style={{ width: `${Math.round((value / max) * 100)}%` }} /></span>;
}

const FACTOR_KEY = "erp.co2-factors";
type Factors = { electricity: string; fuel: string; source: string };

/** CO₂e is shown only after the user enters emission factors and their source; no default factor is assumed. */
function CarbonTab() {
  const db = useDb();
  const [factors, setFactors] = useState<Factors>(() => {
    try { return { electricity: "", fuel: "", source: "", ...JSON.parse(localStorage.getItem(FACTOR_KEY) ?? "{}") }; } catch { return { electricity: "", fuel: "", source: "" }; }
  });
  const save = (next: Factors) => { setFactors(next); localStorage.setItem(FACTOR_KEY, JSON.stringify(next)); };
  const ef = Number(factors.electricity) || 0;
  const ff = Number(factors.fuel) || 0;
  const ready = ef > 0 && ff > 0 && factors.source.trim().length > 0;
  const rows = energyTrend(db);
  return (
    <div>
      <div className="grid gap-3 border-b p-3 sm:grid-cols-3">
        <div className="space-y-1"><Label htmlFor="ef" className="text-xs">Electricity factor (kg CO₂e per kWh)</Label><Input id="ef" type="number" min="0" step="0.0001" value={factors.electricity} onChange={(e) => save({ ...factors, electricity: e.target.value })} /></div>
        <div className="space-y-1"><Label htmlFor="ff" className="text-xs">Fuel factor (kg CO₂e per litre)</Label><Input id="ff" type="number" min="0" step="0.0001" value={factors.fuel} onChange={(e) => save({ ...factors, fuel: e.target.value })} /></div>
        <div className="space-y-1"><Label htmlFor="fs" className="text-xs">Source of the factors</Label><Input id="fs" placeholder="Publication and year" value={factors.source} onChange={(e) => save({ ...factors, source: e.target.value })} /></div>
      </div>
      {!ready ? (
        <p className="px-4 py-8 text-center text-[13px] text-muted-foreground">Enter both emission factors and their source to calculate CO₂e. The factors are stored in this browser only.</p>
      ) : (
        <DataTable<TrendRow>
          caption="CO2e by month"
          columns={[
            { header: "Period", cell: (r) => r.period, mono: true },
            { header: "Electricity", align: "right", mono: true, cell: (r) => `${qty(round4(r.electricity * ef))} kg` },
            { header: "Fuel", align: "right", mono: true, cell: (r) => `${qty(round4(r.fuel * ff))} kg` },
            { header: "Total", align: "right", mono: true, cell: (r) => `${qty(round4(r.electricity * ef + r.fuel * ff))} kg` },
            { header: "Note", cell: (r) => (r.unknown ? <span className="text-warn">{r.unknown} unknown record(s) excluded</span> : "—"), text: (r) => (r.unknown ? `${r.unknown} unknown excluded` : "") },
          ]}
          rows={rows}
          rowKey={(r) => r.period}
        />
      )}
    </div>
  );
}
