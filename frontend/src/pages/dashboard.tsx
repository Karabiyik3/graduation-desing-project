import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "@/lib/api";
import { useIntegrations } from "@/lib/integrations";
import { LIVE } from "@/lib/mode";
import { Boxes, CalendarDays, ChevronRight, Factory, Landmark, ShoppingBag, Truck, Users, Wallet } from "lucide-react";
import { AnomalyCard, BriefingCard, CashFlowCard } from "@/components/insights";
import { Card, CardHeader } from "@/components/ui/card";
import { EmptyState, PageHeader, Stat, StatGrid, StatusBadge } from "@/components/ui/kit";
import { invoiceOpen, invoiceStatus, leaveBalance, lowStock, orderTotal, stockValue } from "@/data/selectors";
import { today, useDb } from "@/data/store";
import { ROLE_LABELS } from "@/data/permissions";
import { useActor } from "@/hooks/use-auth";
import { useTasks } from "@/hooks/use-tasks";
import { date, dateTime, money, plural, qty } from "@/lib/format";

const longDate = new Intl.DateTimeFormat("en-GB", { weekday: "long", day: "numeric", month: "long", year: "numeric" });
const greeting = () => {
  const hour = new Date().getHours();
  return hour < 12 ? "Good morning" : hour < 18 ? "Good afternoon" : "Good evening";
};

function WarehouseValueChart() {
  const db = useDb();
  const rows = db.warehouses.map((w) => ({ name: w.name, value: stockValue(db, w.id) }));
  const max = Math.max(...rows.map((r) => r.value), 1);
  return (
    <Card>
      <CardHeader title="Stock value by warehouse" description="At weighted average cost" />
      <ul className="space-y-3.5 p-4">
        {rows.map((row) => (
          <li key={row.name} title={`${row.name}: ${money(row.value)}`}>
            <div className="mb-1 flex justify-between gap-3 text-[13px]">
              <span>{row.name}</span>
              <span className="num">{money(row.value)}</span>
            </div>
            <div className="h-2 rounded-r bg-muted">
              <div className="h-2 rounded-r bg-primary" style={{ width: `${(row.value / max) * 100}%` }} />
            </div>
          </li>
        ))}
      </ul>
    </Card>
  );
}

interface Rates { date: string; source: string; rates: { code: string; name: string; buying: number | null; selling: number | null }[] }
const rateFormat = new Intl.NumberFormat("en-US", { minimumFractionDigits: 4, maximumFractionDigits: 4 });

/** Central bank (TCMB) indicative rates, cached hourly by the server. */
function ExchangeRatesCard() {
  const [rates, setRates] = useState<Rates | null>(null);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    api.get<Rates>("/v1/exchange-rates").then(setRates, () => setFailed(true));
  }, []);
  return (
    <Card>
      <CardHeader title="Exchange rates" description={rates ? `${rates.source} · ${date(rates.date)}` : "TCMB indicative rates"} />
      {failed ? (
        <EmptyState title="Rates are not available right now" />
      ) : !rates ? (
        <p className="px-4 py-6 text-[13px] text-muted-foreground">Loading…</p>
      ) : (
        <table className="w-full text-[13px]">
          <caption className="sr-only">Exchange rates against the Turkish lira</caption>
          <thead><tr className="border-b text-left text-xs text-muted-foreground"><th className="px-4 py-2 font-medium">Currency</th><th className="px-4 py-2 text-right font-medium">Buying ₺</th><th className="px-4 py-2 text-right font-medium">Selling ₺</th></tr></thead>
          <tbody>
            {rates.rates.map((r) => (
              <tr key={r.code} className="border-b last:border-b-0">
                <td className="px-4 py-2"><span className="font-medium">{r.code}</span> <span className="text-xs text-muted-foreground">{r.name}</span></td>
                <td className="num px-4 py-2 text-right">{r.buying === null ? "—" : rateFormat.format(r.buying)}</td>
                <td className="num px-4 py-2 text-right">{r.selling === null ? "—" : rateFormat.format(r.selling)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Card>
  );
}

export function DashboardPage() {
  const integrations = useIntegrations();
  const db = useDb();
  const { actor, can } = useActor();
  const tasks = useTasks();
  const low = lowStock(db);
  const employee = db.employees.find((e) => e.id === actor.employeeId);
  const leave = employee ? leaveBalance(db, employee) : null;
  const openOf = (kind: "sales" | "purchase") =>
    db.invoices.filter((i) => i.kind === kind).reduce((sum, i) => sum + invoiceOpen(db, i), 0);
  const openSales = db.orders.filter((o) => o.kind === "sales" && (o.status === "Approved" || o.status === "Partial"));
  const pendingPurchases = db.orders.filter((o) => o.kind === "purchase" && o.status === "Pending Approval");
  const overdueOf = (kind: "sales" | "purchase") =>
    db.invoices.filter((i) => i.kind === kind && invoiceStatus(db, i, today()) === "Overdue").length;
  const overdueSales = overdueOf("sales");
  const overduePurchases = overdueOf("purchase");
  const planned = db.productionOrders.filter((o) => o.status === "Planned").length;
  const pendingLeaves = db.leaves.filter((l) => l.status === "Pending").length;

  const statCount = [can("sales.read"), can("purchase.read"), can("stock.read"), can("finance.read"), can("finance.read"), can("production.read"), can("hr.read"), !!leave].filter(Boolean).length;
  const showRates = LIVE && !!integrations?.exchangeRates && (can("finance.read") || can("purchase.read") || can("sales.read"));
  const cardCount = 1 + (can("stock.read") ? 2 : 0) + (can("audit.read") ? 1 : 0) + (showRates ? 1 : 0);

  return (
    <>
      <PageHeader
        title={`${greeting()}, ${actor.name.split(" ")[0]}`}
        description={`${longDate.format(new Date())} · ${ROLE_LABELS[actor.role]}${tasks.length ? ` · ${plural(tasks.length, "item")} waiting for you` : " · nothing waiting for you"}`}
      />

      <StatGrid count={statCount}>
        {can("sales.read") && <Stat icon={Truck} to="/sales" label="Open sales orders" value={openSales.length} hint={money(openSales.reduce((s, o) => s + orderTotal(o).gross, 0))} />}
        {can("purchase.read") && <Stat icon={ShoppingBag} to="/purchasing" label="Purchases awaiting approval" value={pendingPurchases.length} hint={money(pendingPurchases.reduce((s, o) => s + orderTotal(o).gross, 0))} />}
        {can("stock.read") && <Stat icon={Boxes} to="/inventory" label="Stock value" value={money(stockValue(db))} hint={low.length ? `${plural(low.length, "product")} below reorder level` : "Everything above reorder level"} tone={low.length ? "warn" : undefined} />}
        {can("finance.read") && <Stat icon={Wallet} to="/invoices?tab=sales" label="Open receivables" value={money(openOf("sales"))} hint={overdueSales ? `${plural(overdueSales, "invoice")} overdue` : "Nothing overdue"} tone={overdueSales ? "bad" : undefined} />}
        {can("finance.read") && <Stat icon={Landmark} to="/invoices?tab=purchase" label="Open payables" value={money(openOf("purchase"))} hint={overduePurchases ? `${plural(overduePurchases, "invoice")} overdue` : "Nothing overdue"} tone={overduePurchases ? "bad" : undefined} />}
        {can("production.read") && <Stat icon={Factory} to="/production" label="Planned production" value={planned} hint={plural(planned, "order")} />}
        {can("hr.read") && <Stat icon={Users} to="/hr?tab=leave" label="Pending leave" value={pendingLeaves} hint={plural(pendingLeaves, "request")} tone={pendingLeaves ? "warn" : undefined} />}
        {leave && <Stat icon={CalendarDays} to="/my-leave" label="Annual leave remaining" value={plural(leave.remaining, "day")} hint={leave.pending ? `${plural(leave.pending, "day")} awaiting approval` : "Nothing pending"} />}
      </StatGrid>

      {LIVE && (
        <div className="mb-4 grid items-start gap-4 lg:grid-cols-2">
          <BriefingCard />
          <AnomalyCard />
          <CashFlowCard />
        </div>
      )}

      <div className={cardCount > 1 ? "grid gap-4 lg:grid-cols-2" : "grid gap-4"}>
        <Card>
          <CardHeader title="Pending work" description={tasks.length ? plural(tasks.length, "item") : undefined} />
          {tasks.length === 0 ? (
            <EmptyState title="You have no pending work" />
          ) : (
            <ul className="max-h-80 overflow-y-auto">
              {tasks.map((task) => (
                <li key={task.label} className="border-b last:border-b-0">
                  <Link to={task.to} className="flex items-center gap-3 px-4 py-2.5 hover:bg-muted/60">
                    <span className="min-w-0 flex-1 truncate text-[13px] font-medium">{task.label}</span>
                    <span className="text-xs text-muted-foreground">{task.detail}</span>
                    <ChevronRight className="size-4 text-muted-foreground" aria-hidden />
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </Card>

        {can("stock.read") && <WarehouseValueChart />}
        {showRates && <ExchangeRatesCard />}

        {can("stock.read") && (
          <Card>
            <CardHeader title="Products at reorder level" />
            {low.length === 0 ? (
              <EmptyState title="All products are above reorder level" />
            ) : (
              <ul>
                {low.map(({ product, qty: amount }) => (
                  <li key={product.id} className="flex items-center justify-between gap-3 border-b px-4 py-2.5 text-[13px] last:border-b-0">
                    <span className="truncate">{product.name}</span>
                    <span className="num text-muted-foreground">
                      {qty(amount)} / {qty(product.reorderLevel)} {product.unit}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        )}

        {can("audit.read") && (
          <Card>
            <CardHeader title="Recent activity" action={<Link to="/admin/audit" className="text-xs text-primary hover:underline">View all</Link>} />
            <ul>
              {[...db.audit].sort((a, b) => b.at.localeCompare(a.at)).slice(0, 6).map((event) => (
                <li key={event.id} className="flex items-center gap-3 border-b px-4 py-2 text-[13px] last:border-b-0">
                  <span className="min-w-0 flex-1">
                    <span className="block truncate">{event.action} · {event.reference}</span>
                    <span className="block text-xs text-muted-foreground">{event.actor} · {dateTime(event.at)}</span>
                  </span>
                  <StatusBadge status={event.outcome} />
                </li>
              ))}
            </ul>
          </Card>
        )}
      </div>
    </>
  );
}
