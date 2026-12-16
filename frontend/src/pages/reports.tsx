import { useMemo, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { ArrowLeft, Printer } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { Input } from "@/components/ui/input";
import { Badge, DefinitionList, EmptyState, PageHeader, Stat, StatGrid, StatusBadge, Tabs, useTab } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import {
  AGING_BUCKETS,
  accountBalances,
  agingReport,
  balanceSheet,
  budgetVsActual,
  costCenterReport,
  cashForecast,
  incomeStatement,
  openOrderExposure,
  partnerStatement,
  vatSummary,
  type StatementRow,
} from "@/data/reports";
import { invoiceOpen, invoiceStatus, partnerName } from "@/data/selectors";
import { saveBudget, today, useDb } from "@/data/store";
import { attempt } from "@/components/ui/kit";
import type { OrderKind } from "@/data/types";
import { useActor } from "@/hooks/use-auth";
import { date, money, plural, round2 } from "@/lib/format";

/* Partner detail with account statement */

export function PartnerDetailPage() {
  const { id } = useParams();
  const db = useDb();
  const { can } = useActor();
  const navigate = useNavigate();
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const partner = db.partners.find((p) => p.id === id);
  if (!partner) return <EmptyState title="Partner not found" />;

  const finance = can("finance.read");
  const statement = partnerStatement(db, partner.id, from, to || undefined);
  const balance = partnerStatement(db, partner.id).closing;
  const exposure = partner.kind === "Customer" ? openOrderExposure(db, partner.id) : 0;
  const overdue = db.invoices.filter((i) => i.partnerId === partner.id && invoiceStatus(db, i, today()) === "Overdue");
  const orders = db.orders.filter((o) => o.partnerId === partner.id);
  const limit = partner.creditLimit ?? 0;

  const columns: Column<StatementRow>[] = [
    { header: "Date", cell: (r) => date(r.date), mono: true },
    { header: "Document", cell: (r) => (r.link ? <Link className="num text-primary hover:underline" to={r.link} onClick={(e) => e.stopPropagation()}>{r.document}</Link> : <span className="num">{r.document}</span>), text: (r) => r.document },
    { header: "Type", cell: (r) => r.type },
    { header: "Debit", align: "right", mono: true, cell: (r) => (r.debit ? money(r.debit) : "—") },
    { header: "Credit", align: "right", mono: true, cell: (r) => (r.credit ? money(r.credit) : "—") },
    { header: "Balance", align: "right", mono: true, cell: (r) => money(r.balance) },
  ];

  return (
    <>
      <PageHeader
        back={<Link to="/partners" className="mb-2 inline-flex items-center gap-1 text-xs text-muted-foreground hover:text-foreground print:hidden"><ArrowLeft className="size-3.5" />Partners</Link>}
        title={<span className="flex items-center gap-2.5">{partner.name}<Badge tone={partner.kind === "Customer" ? "info" : "neutral"}>{partner.kind}</Badge></span>}
        description={`${partner.id} · ${partner.city} · tax no ${partner.taxNo}`}
        actions={<Button variant="outline" onClick={() => window.print()}><Printer />Print / PDF</Button>}
      />
      {finance && (
        <StatGrid>
          <Stat label={partner.kind === "Customer" ? "Receivable balance" : "Payable balance"} value={money(balance)} />
          <Stat label="Overdue invoices" value={overdue.length} hint={money(round2(overdue.reduce((s, i) => s + invoiceOpen(db, i), 0)))} tone={overdue.length ? "bad" : undefined} />
          {partner.kind === "Customer" && <Stat label="Open orders not invoiced" value={money(exposure)} />}
          {partner.kind === "Customer" && (
            <Stat
              label="Credit limit"
              value={limit ? money(limit) : "No limit"}
              hint={limit ? `Used ${money(round2(balance + exposure))}` : undefined}
              tone={limit && balance + exposure > limit ? "bad" : undefined}
            />
          )}
        </StatGrid>
      )}
      <div className="space-y-4">
        <Card>
          <DefinitionList items={[["Payment terms", plural(partner.termDays, "day")], ["Status", <StatusBadge status={partner.active ? "Active" : "Inactive"} />], ["Orders", orders.length], ["Code", <span className="num">{partner.id}</span>]]} />
        </Card>
        {finance ? (
          <Card>
            <CardHeader title="Account statement" description={`Opening ${money(statement.opening)} · closing ${money(statement.closing)}`} />
            <div className="flex flex-wrap items-end gap-3 border-b p-2.5 print:hidden">
              <div className="space-y-1"><Label htmlFor="st-from" className="text-xs">From</Label><Input id="st-from" type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></div>
              <div className="space-y-1"><Label htmlFor="st-to" className="text-xs">To</Label><Input id="st-to" type="date" value={to} onChange={(e) => setTo(e.target.value)} /></div>
            </div>
            <DataTable caption={`Statement ${partner.id}`} columns={columns} rows={statement.rows} rowKey={(r) => r.document} pageSize={20} emptyTitle="No movements in this range" />
          </Card>
        ) : (
          <Card><EmptyState title="Account statement needs finance access" /></Card>
        )}
        <Card>
          <CardHeader title="Orders" />
          <DataTable<(typeof orders)[number]>
            caption={`Orders ${partner.id}`}
            columns={[
              { header: "No", cell: (o) => o.id, mono: true, sort: (o) => o.id },
              { header: "Date", cell: (o) => date(o.date), mono: true, sort: (o) => o.date },
              { header: "Status", cell: (o) => <StatusBadge status={o.status} /> },
            ]}
            rows={orders}
            rowKey={(o) => o.id}
            onRowClick={(o) => navigate(`/${o.kind === "sales" ? "sales" : "purchasing"}/${o.id}`)}
            emptyTitle="No orders"
          />
        </Card>
      </div>
    </>
  );
}

/* Finance reports */

function AgingTable({ kind }: { kind: OrderKind }) {
  const db = useDb();
  const navigate = useNavigate();
  const rows = agingReport(db, kind, today());
  type Row = (typeof rows)[number];
  const columns: Column<Row>[] = [
    { header: "Partner", cell: (r) => <span className="font-medium">{partnerName(db, r.partnerId)}</span>, sort: (r) => partnerName(db, r.partnerId) },
    ...AGING_BUCKETS.map((b): Column<Row> => ({ header: b === "Not due" ? "Not due" : `${b} days`, align: "right", mono: true, cell: (r) => (r.buckets[b] ? <span className={b === "Not due" ? "" : "text-bad"}>{money(r.buckets[b])}</span> : "—"), text: (r) => r.buckets[b], sort: (r) => r.buckets[b] })),
    { header: "Total", align: "right", mono: true, cell: (r) => money(r.total), sort: (r) => r.total },
  ];
  const totals = AGING_BUCKETS.map((b) => round2(rows.reduce((s, r) => s + r.buckets[b], 0)));
  return (
    <>
      <StatGrid count={5}>
        {AGING_BUCKETS.slice(0, 4).map((b, i) => <Stat key={b} label={b === "Not due" ? "Not due" : `${b} days overdue`} value={money(totals[i])} tone={i > 0 && totals[i] ? "warn" : undefined} />)}
      </StatGrid>
      <Card>
        <DataTable caption={`${kind === "sales" ? "Receivables" : "Payables"} ageing`} columns={columns} rows={rows} rowKey={(r) => r.partnerId} onRowClick={(r) => navigate(`/partners/${r.partnerId}`)} emptyTitle="No open invoices" />
      </Card>
    </>
  );
}

function CashForecast() {
  const db = useDb();
  const forecast = cashForecast(db, today());
  return (
    <>
      <StatGrid>
        <Stat label="Overdue receivables" value={money(forecast.overdueIn)} tone={forecast.overdueIn ? "warn" : undefined} />
        <Stat label="Overdue payables" value={money(forecast.overdueOut)} tone={forecast.overdueOut ? "warn" : undefined} />
        <Stat label="Net in 90 days" value={money(forecast.windows[2].cumulative)} />
        <Stat label="Due after 90 days" value={money(round2(forecast.later.inflow - forecast.later.outflow))} />
      </StatGrid>
      <Card>
        <CardHeader title="Expected cash movement" description="Calculated from open invoice due dates. Overdue amounts are counted in the first 30 days." />
        <DataTable<ReturnType<typeof cashForecast>["windows"][number]>
          caption="Cash forecast"
          columns={[
            { header: "Window", cell: (w) => `${w.days} days (until ${date(w.until)})` },
            { header: "Collections", align: "right", mono: true, cell: (w) => money(w.inflow) },
            { header: "Payments", align: "right", mono: true, cell: (w) => money(w.outflow) },
            { header: "Net", align: "right", mono: true, cell: (w) => <span className={w.net < 0 ? "text-bad" : ""}>{money(w.net)}</span>, text: (w) => w.net },
            { header: "Cumulative", align: "right", mono: true, cell: (w) => money(w.cumulative) },
          ]}
          rows={forecast.windows}
          rowKey={(w) => String(w.days)}
        />
      </Card>
    </>
  );
}

function VatReport() {
  const db = useDb();
  const rows = vatSummary(db);
  type Row = (typeof rows)[number];
  const periods = [...new Set(rows.map((r) => r.period))];
  const columns: Column<Row>[] = [
    { header: "Period", cell: (r) => r.period, mono: true, sort: (r) => r.period },
    { header: "Rate", align: "right", mono: true, cell: (r) => `${r.rate}%` },
    { header: "Sales net", align: "right", mono: true, cell: (r) => money(r.salesNet) },
    { header: "Output VAT", align: "right", mono: true, cell: (r) => money(r.outputVat) },
    { header: "Purchases net", align: "right", mono: true, cell: (r) => money(r.purchaseNet) },
    { header: "Input VAT", align: "right", mono: true, cell: (r) => money(r.inputVat) },
  ];
  return (
    <>
      <Card className="mb-4">
        <CardHeader title="VAT payable per period" description="Output VAT minus deductible VAT, from issued invoices. Demo calculation; not a tax return." />
        <DataTable<string>
          caption="VAT payable"
          columns={[
            { header: "Period", cell: (p: string) => p, mono: true },
            { header: "Output VAT", align: "right", mono: true, cell: (p: string) => money(round2(rows.filter((r) => r.period === p).reduce((s, r) => s + r.outputVat, 0))) },
            { header: "Input VAT", align: "right", mono: true, cell: (p: string) => money(round2(rows.filter((r) => r.period === p).reduce((s, r) => s + r.inputVat, 0))) },
            {
              header: "Payable",
              align: "right",
              mono: true,
              cell: (p: string) => {
                const net = round2(rows.filter((r) => r.period === p).reduce((s, r) => s + r.outputVat - r.inputVat, 0));
                return net >= 0 ? money(net) : `${money(-net)} carried forward`;
              },
            },
          ]}
          rows={periods}
          rowKey={(p) => p}
          emptyTitle="No invoices yet"
        />
      </Card>
      <Card>
        <CardHeader title="Breakdown by rate" />
        <DataTable caption="VAT by rate" columns={columns} rows={rows} rowKey={(r) => `${r.period}-${r.rate}`} emptyTitle="No invoices yet" />
      </Card>
    </>
  );
}

function Statements() {
  const db = useDb();
  const [from, setFrom] = useState("");
  const [to, setTo] = useState(today());
  const balances = useMemo(() => accountBalances(db, from, to || undefined), [db, from, to]);
  const income = incomeStatement(balances);
  const sheet = balanceSheet(accountBalances(db, "", to || undefined));
  const line = (code: string, name: string, amount: number) => (
    <li key={code} className="flex justify-between border-b px-4 py-1.5 text-[13px] last:border-b-0"><span><span className="num mr-2 text-muted-foreground">{code}</span>{name}</span><span className="num">{money(amount)}</span></li>
  );
  const total = (label: string, amount: number) => <li className="flex justify-between bg-muted/60 px-4 py-2 text-[13px] font-semibold"><span>{label}</span><span className="num">{money(amount)}</span></li>;
  return (
    <>
      <div className="mb-4 flex flex-wrap items-end gap-3 print:hidden">
        <div className="space-y-1"><Label htmlFor="fs-from" className="text-xs">Income from</Label><Input id="fs-from" type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></div>
        <div className="space-y-1"><Label htmlFor="fs-to" className="text-xs">As of</Label><Input id="fs-to" type="date" value={to} onChange={(e) => setTo(e.target.value)} /></div>
        <Button variant="outline" onClick={() => window.print()}><Printer />Print / PDF</Button>
      </div>
      <div className="grid gap-4 lg:grid-cols-2">
        <Card>
          <CardHeader title="Income statement" description={from ? `${date(from)} – ${date(to)}` : `Up to ${date(to)}`} />
          <ul>
            {income.revenue.map((a) => line(a.code, a.name, a.amount))}
            {total("Revenue", income.totalRevenue)}
            {income.expense.map((a) => line(a.code, a.name, a.amount))}
            {total("Expenses", income.totalExpense)}
            {total(income.result >= 0 ? "Profit" : "Loss", income.result)}
          </ul>
        </Card>
        <Card>
          <CardHeader title="Balance sheet" description={`As of ${date(to)}`} />
          <ul>
            {sheet.assets.map((a) => line(a.code, a.name, a.amount))}
            {total("Assets", sheet.totalAssets)}
            {sheet.liabilities.map((a) => line(a.code, a.name, a.amount))}
            {line("—", "Current period result", sheet.result)}
            {total("Liabilities and equity", sheet.totalLiabilities)}
          </ul>
          {!sheet.balanced && <p className="px-4 py-2 text-xs text-bad">Assets and liabilities differ; check unposted or unbalanced entries.</p>}
        </Card>
      </div>
    </>
  );
}

export function FinanceReportsPage() {
  const [tab, setTab] = useTab("receivables");
  return (
    <>
      <PageHeader title="Financial reports" description="Calculated from posted invoices, payments and journal entries." />
      <Tabs
        value={tab}
        onChange={setTab}
        tabs={[
          { id: "receivables", label: "Receivables ageing" },
          { id: "payables", label: "Payables ageing" },
          { id: "cash", label: "Cash forecast" },
          { id: "vat", label: "VAT" },
          { id: "statements", label: "Income & balance sheet" },
          { id: "budget", label: "Budget vs actual" },
          { id: "costcenters", label: "Cost centers" },
        ]}
      />
      {tab === "receivables" && <AgingTable kind="sales" />}
      {tab === "payables" && <AgingTable kind="purchase" />}
      {tab === "cash" && <CashForecast />}
      {tab === "vat" && <VatReport />}
      {tab === "statements" && <Statements />}
      {tab === "budget" && <BudgetTab />}
      {tab === "costcenters" && <CostCenterTab />}
    </>
  );
}

function BudgetTab() {
  const db = useDb();
  const { can } = useActor();
  const [period, setPeriod] = useState(today().slice(0, 7));
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const rows = budgetVsActual(db, period);
  const extra = db.accounts.filter((a) => !rows.some((r) => r.code === a.code));
  const [adding, setAdding] = useState("");
  const editable = can("finance.write");
  const save = (account: string) => {
    const value = Number(drafts[account]);
    if (!(value >= 0)) return;
    attempt(() => saveBudget(account, period, value), "Budget saved.");
  };
  type Row = (typeof rows)[number];
  const columns: Column<Row>[] = [
    { header: "Account", cell: (r) => <span><span className="num mr-2">{r.code}</span>{r.name}</span>, sort: (r) => r.code },
    {
      header: "Budget",
      align: "right",
      cell: (r) =>
        editable ? (
          <span className="flex items-center justify-end gap-1">
            <Input aria-label={`Budget ${r.code}`} className="h-7 w-28 text-right" type="number" min="0" step="0.01" value={drafts[r.code] ?? String(r.budget || "")} onChange={(e) => setDrafts({ ...drafts, [r.code]: e.target.value })} />
            {drafts[r.code] !== undefined && Number(drafts[r.code]) !== r.budget && <Button size="sm" variant="outline" className="h-7" onClick={() => save(r.code)}>Save</Button>}
          </span>
        ) : (
          <span className="num">{money(r.budget)}</span>
        ),
      text: (r) => r.budget,
    },
    { header: "Actual", align: "right", mono: true, cell: (r) => money(r.actual), sort: (r) => r.actual },
    { header: "Variance", align: "right", mono: true, cell: (r) => <span className={r.type === "Revenue" ? (r.variance < 0 ? "text-bad" : "") : r.variance > 0 ? "text-bad" : ""}>{money(r.variance)}</span>, sort: (r) => r.variance },
    { header: "Used", align: "right", mono: true, cell: (r) => (r.used === null ? "—" : `${r.used} %`), sort: (r) => r.used ?? -1 },
  ];
  return (
    <Card>
      <div className="flex flex-wrap items-end gap-3 border-b px-4 py-3">
        <div className="space-y-1">
          <Label htmlFor="budget-month" className="text-xs">Month</Label>
          <Input id="budget-month" type="month" className="w-40" value={period} onChange={(e) => { setPeriod(e.target.value); setDrafts({}); }} />
        </div>
        {editable && extra.length > 0 && (
          <div className="flex items-end gap-2">
            <div className="space-y-1">
              <Label htmlFor="budget-add" className="text-xs">Add account</Label>
              <select id="budget-add" className="h-9 rounded-md border bg-background px-2 text-[13px]" value={adding} onChange={(e) => setAdding(e.target.value)}>
                <option value="">Choose…</option>
                {extra.map((a) => <option key={a.code} value={a.code}>{a.code} {a.name}</option>)}
              </select>
            </div>
            <Button size="sm" variant="outline" disabled={!adding} onClick={() => { attempt(() => saveBudget(adding, period, 0), "Account added to the budget."); setAdding(""); }}>Add</Button>
          </div>
        )}
      </div>
      <DataTable<Row> caption="Budget vs actual" columns={columns} rows={rows} rowKey={(r) => r.code} emptyTitle="No budget or posted income and expense this month" />
    </Card>
  );
}

function CostCenterTab() {
  const db = useDb();
  const [from, setFrom] = useState(`${today().slice(0, 4)}-01-01`);
  const [to, setTo] = useState(today());
  const rows = costCenterReport(db, from, to);
  type Row = (typeof rows)[number];
  const totals = [...new Set(rows.map((r) => r.costCenter))].map((c) => ({ costCenter: c, net: round2(rows.filter((r) => r.costCenter === c).reduce((s, r) => s + r.net, 0)) }));
  const columns: Column<Row>[] = [
    { header: "Cost center", cell: (r) => <Badge>{r.costCenter}</Badge>, sort: (r) => r.costCenter },
    { header: "Account", cell: (r) => <span className="num">{r.account}</span>, sort: (r) => r.account },
    { header: "Debit", align: "right", mono: true, cell: (r) => money(r.debit) },
    { header: "Credit", align: "right", mono: true, cell: (r) => money(r.credit) },
    { header: "Net", align: "right", mono: true, cell: (r) => money(r.net), sort: (r) => r.net },
  ];
  return (
    <div className="space-y-4">
      <StatGrid>
        {totals.slice(0, 4).map((t) => <Stat key={t.costCenter} label={t.costCenter} value={money(t.net)} hint="Net debit" />)}
      </StatGrid>
      <Card>
        <div className="flex flex-wrap items-end gap-3 border-b px-4 py-3">
          <div className="space-y-1"><Label htmlFor="cc-from" className="text-xs">From</Label><Input id="cc-from" type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></div>
          <div className="space-y-1"><Label htmlFor="cc-to" className="text-xs">To</Label><Input id="cc-to" type="date" value={to} onChange={(e) => setTo(e.target.value)} /></div>
          <p className="text-xs text-muted-foreground">Cost centers are set on manual journal lines.</p>
        </div>
        <DataTable<Row> caption="Cost centers" columns={columns} rows={rows} rowKey={(r) => `${r.costCenter}|${r.account}`} emptyTitle="No journal line has a cost center in this period" />
      </Card>
    </div>
  );
}
