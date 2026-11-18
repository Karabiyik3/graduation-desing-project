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
      .filter((o) => o.kind === "purchase" && o.status === "Onay Bekliyor")
      .forEach((o) => tasks.push({ label: `${o.id} karar bekliyor`, detail: money(orderTotal(o).gross), to: `/purchasing/${o.id}` }));
  }
  if (can("purchase.write")) {
    db.orders
      .filter((o) => o.kind === "purchase" && o.status === "Taslak")
      .forEach((o) => tasks.push({ label: `${o.id} taslak`, detail: "Onaya gönderilmedi", to: `/purchasing/${o.id}` }));
  }
  if (can("purchase.receive")) {
    db.orders
      .filter((o) => o.kind === "purchase" && (o.status === "Onaylandı" || o.status === "Kısmi"))
      .forEach((o) => tasks.push({ label: `${o.id} mal kabul`, detail: "Teslim alınacak ürün var", to: `/purchasing/${o.id}` }));
  }
  if (can("sales.deliver")) {
    db.orders
      .filter((o) => o.kind === "sales" && (o.status === "Onaylandı" || o.status === "Kısmi"))
      .forEach((o) => tasks.push({ label: `${o.id} teslimat`, detail: "Sevk edilecek ürün var", to: `/sales/${o.id}` }));
  }
  if (can("finance.write")) {
    db.orders
      .filter((o) => o.lines.some((l) => l.fulfilled > l.invoiced))
      .forEach((o) => tasks.push({ label: `${o.id} faturalanacak`, detail: "Faturasız teslim/kabul var", to: `/${o.kind === "sales" ? "sales" : "purchasing"}/${o.id}` }));
    db.invoices
      .filter((i) => invoiceStatus(db, i, today()) === "Vadesi Geçti")
      .forEach((i) => tasks.push({ label: `${i.id} vadesi geçti`, detail: money(invoiceOpen(db, i)), to: `/invoices/${i.id}` }));
  }
  if (can("production.write")) {
    db.productionOrders
      .filter((o) => o.status === "Planlandı")
      .forEach((o) => {
        const short = requirements(db, o).some((r) => r.shortage > 0);
        tasks.push({ label: `${o.id} ${short ? "malzeme eksik" : "tamamlanabilir"}`, detail: `${qty(o.qty)} adet`, to: `/production/${o.id}` });
      });
  }
  if (can("leave.decide")) {
    db.leaves
      .filter((l) => l.status === "Bekliyor" && l.employeeId !== actor.employeeId)
      .forEach((l) => tasks.push({ label: `${l.id} izin kararı`, detail: `${l.days} gün`, to: "/hr?tab=leave" }));
  }
  return tasks;
}

function WarehouseValueChart() {
  const db = useDb();
  const rows = db.warehouses.map((w) => ({ name: w.name, value: stockValue(db, w.id) }));
  const max = Math.max(...rows.map((r) => r.value), 1);
  return (
    <Card>
      <CardHeader title="Depo bazında stok değeri" description="Ağırlıklı ortalama maliyetle" />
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
  const openSales = db.orders.filter((o) => o.kind === "sales" && (o.status === "Onaylandı" || o.status === "Kısmi"));
  const pendingPurchases = db.orders.filter((o) => o.kind === "purchase" && o.status === "Onay Bekliyor");
  const overdueOf = (kind: "sales" | "purchase") =>
    db.invoices.filter((i) => i.kind === kind && invoiceStatus(db, i, today()) === "Vadesi Geçti").length;
  const overdueSales = overdueOf("sales");
  const overduePurchases = overdueOf("purchase");
  const planned = db.productionOrders.filter((o) => o.status === "Planlandı").length;
  const pendingLeaves = db.leaves.filter((l) => l.status === "Bekliyor").length;

  return (
    <>
      <PageHeader title={`Merhaba, ${actor.name.split(" ")[0]}`} description="Rolünüzle ilgili güncel özet ve bekleyen işler." />

      <StatGrid>
        {can("sales.read") && <Stat label="Açık satış siparişi" value={openSales.length} hint={money(openSales.reduce((s, o) => s + orderTotal(o).gross, 0))} />}
        {can("purchase.read") && <Stat label="Onay bekleyen alım" value={pendingPurchases.length} hint={money(pendingPurchases.reduce((s, o) => s + orderTotal(o).gross, 0))} />}
        {can("stock.read") && <Stat label="Stok değeri" value={money(stockValue(db))} hint={low.length ? `${low.length} ürün eşik altında` : "Eşik altında ürün yok"} tone={low.length ? "warn" : undefined} />}
        {can("finance.read") && <Stat label="Açık alacak" value={money(openOf("sales"))} hint={overdueSales ? `${overdueSales} fatura vadesi geçti` : "Vadesi geçen yok"} tone={overdueSales ? "bad" : undefined} />}
        {can("finance.read") && <Stat label="Açık borç" value={money(openOf("purchase"))} hint={overduePurchases ? `${overduePurchases} fatura vadesi geçti` : "Vadesi geçen yok"} tone={overduePurchases ? "bad" : undefined} />}
        {can("production.read") && <Stat label="Planlanan üretim" value={planned} hint="emir" />}
        {can("hr.read") && <Stat label="Bekleyen izin" value={pendingLeaves} hint="talep" />}
        {leave && <Stat label="Kalan yıllık izin" value={`${leave.remaining} gün`} hint={leave.pending ? `${leave.pending} gün onay bekliyor` : undefined} />}
      </StatGrid>

      <div className="grid gap-4 lg:grid-cols-2">
        <Card>
          <CardHeader title="Bekleyen işler" description={tasks.length ? `${tasks.length} iş` : undefined} />
          {tasks.length === 0 ? (
            <EmptyState title="Bekleyen işiniz yok" />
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
            <CardHeader title="Yeniden sipariş eşiğindeki ürünler" />
            {low.length === 0 ? (
              <EmptyState title="Tüm ürünler eşiğin üzerinde" />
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
            <CardHeader title="Son işlemler" action={<Link to="/admin/audit" className="text-xs text-primary hover:underline">Tümü</Link>} />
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
