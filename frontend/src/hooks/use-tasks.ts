import { invoiceOpen, invoiceStatus, orderTotal, requirements } from "@/data/selectors";
import { today, useDb } from "@/data/store";
import { useActor } from "@/hooks/use-auth";
import { money, plural } from "@/lib/format";

export interface Task {
  label: string;
  detail: string;
  to: string;
}

/** Work waiting for the signed-in role; shared by the dashboard and the header notifications. */
export function useTasks() {
  const db = useDb();
  const { actor, can } = useActor();
  const tasks: Task[] = [];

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
        tasks.push({ label: `${o.id} ${short ? "material shortage" : "ready to complete"}`, detail: plural(o.qty, "unit"), to: `/production/${o.id}` });
      });
  }
  if (can("leave.decide")) {
    db.leaves
      .filter((l) => l.status === "Pending" && l.employeeId !== actor.employeeId)
      .forEach((l) => tasks.push({ label: `${l.id} leave decision`, detail: plural(l.days, "day"), to: "/hr?tab=leave" }));
  }
  return tasks;
}

