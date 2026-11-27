import { Link } from "react-router-dom";
import { ChevronRight } from "lucide-react";
import { Card, CardHeader } from "@/components/ui/card";
import { EmptyState, PageHeader, Stat, StatGrid, StatusBadge } from "@/components/ui/kit";
import {
  invoiceOpen,
  invoiceStatus,
  leaveBalance,
  lowStock,
  orderTotal,
  requirements,
  stockValue,
} from "@/data/selectors";
import { today, useDb } from "@/data/store";
import { useActor } from "@/hooks/use-auth";
import { dateTime, money, qty } from "@/lib/format";

function useTasks() {
  const db = useDb();
  const { actor, can } = useActor();
  const tasks: { label: string; detail: string; to: string }[] = [];

  if (can("purchase.decide")) {
    db.orders
      .filter((o) => o.kind === "purchase" && o.status === "Pending Approval")
      .forEach((o) => tasks.push({ label: `${o.id} awaiting decision`, detail: money(orderTotal(o).gross), to: `/purchasing/${o.id}` }));
  }
  if (can("purchase.write")) {
    db.orders
      .filter((o) => o.kind === "purchase" && o.status === "Draft")
      .forEach((o) => tasks.push({ label: `${o.id} draft`, detail: "Not submitted for approval", to: `/purchasing/${o.id}` }));
  }
  if (can("purchase.receive")) {
    db.orders
      .filter((o) => o.kind === "purchase" && (o.status === "Approved" || o.status === "Partial"))
      .forEach((o) => tasks.push({ label: `${o.id} goods receipt`, detail: "Items waiting to be received", to: `/purchasing/${o.id}` }));
  }
  if (can("sales.deliver")) {
    db.orders
      .filter((o) => o.kind === "sales" && (o.status === "Approved" || o.status === "Partial"))
      .forEach((o) => tasks.push({ label: `${o.id} delivery`, detail: "Items waiting to be shipped", to: `/sales/${o.id}` }));
  }
  if (can("finance.write")) {
    db.orders
      .filter((o) => o.lines.some((l) => l.fulfilled > l.invoiced))
      .forEach((o) => tasks.push({ label: `${o.id} to invoice`, detail: "Uninvoiced delivery/receipt", to: `/${o.kind === "sales" ? "sales" : "purchasing"}/${o.id}` }));
    db.invoices
      .filter((i) => invoiceStatus(db, i, today()) === "Overdue")
      .forEach((i) => tasks.push({ label: `${i.id} overdue`, detail: money(invoiceOpen(db, i)), to: `/invoices/${i.id}` }));
  }
  if (can("production.write")) {
    db.productionOrders
      .filter((o) => o.status === "Planned")
      .forEach((o) => {
        const short = requirements(db, o).some((r) => r.shortage > 0);
        tasks.push({ label: `${o.id} ${short ? "material shortage" : "ready to complete"}`, detail: `${qty(o.qty)} units`, to: `/production/${o.id}` });
      });
  }
  if (can("leave.decide")) {
    db.leaves
      .filter((l) => l.status === "Pending" && l.employeeId !== actor.employeeId)
      .forEach((l) => tasks.push({ label: `${l.id} leave decision`, detail: `${l.days} days`, to: "/hr?tab=leave" }));
  }
  return tasks;
}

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

export function DashboardPage() {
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
  const cardCount = 1 + (can("stock.read") ? 2 : 0) + (can("audit.read") ? 1 : 0);

  return (
    <>
      <PageHeader title={`Hello, ${actor.name.split(" ")[0]}`} description="Current summary and pending work for your role." />

      <StatGrid count={statCount}>
        {can("sales.read") && <Stat label="Open sales orders" value={openSales.length} hint={money(openSales.reduce((s, o) => s + orderTotal(o).gross, 0))} />}
        {can("purchase.read") && <Stat label="Purchases awaiting approval" value={pendingPurchases.length} hint={money(pendingPurchases.reduce((s, o) => s + orderTotal(o).gross, 0))} />}
        {can("stock.read") && <Stat label="Stock value" value={money(stockValue(db))} hint={low.length ? `${low.length} products below reorder level` : "No products below reorder level"} tone={low.length ? "warn" : undefined} />}
        {can("finance.read") && <Stat label="Open receivables" value={money(openOf("sales"))} hint={overdueSales ? `${overdueSales} invoices overdue` : "Nothing overdue"} tone={overdueSales ? "bad" : undefined} />}
        {can("finance.read") && <Stat label="Open payables" value={money(openOf("purchase"))} hint={overduePurchases ? `${overduePurchases} invoices overdue` : "Nothing overdue"} tone={overduePurchases ? "bad" : undefined} />}
        {can("production.read") && <Stat label="Planned production" value={planned} hint="orders" />}
        {can("hr.read") && <Stat label="Pending leave" value={pendingLeaves} hint="requests" />}
        {leave && <Stat label="Annual leave remaining" value={`${leave.remaining} days`} hint={leave.pending ? `${leave.pending} days awaiting approval` : undefined} />}
      </StatGrid>

      <div className={cardCount > 1 ? "grid gap-4 lg:grid-cols-2" : "grid gap-4"}>
        <Card>
          <CardHeader title="Pending work" description={tasks.length ? `${tasks.length} items` : undefined} />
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
