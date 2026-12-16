import { round2, round4 } from "@/lib/format";
import { isHoliday } from "@/lib/holidays";
import type { Db, Employee, Invoice, Order, ProductionOrder } from "@/data/types";

export const productName = (db: Db, id: string) => db.products.find((p) => p.id === id)?.name ?? id;
export const partnerName = (db: Db, id: string) => db.partners.find((p) => p.id === id)?.name ?? id;
export const warehouseName = (db: Db, id: string) => db.warehouses.find((w) => w.id === id)?.name ?? id;
export const employeeName = (db: Db, id: string) => db.employees.find((e) => e.id === id)?.name ?? id;
export const accountName = (db: Db, code: string) => db.accounts.find((a) => a.code === code)?.name ?? code;

export function linesTotal(lines: { qty: number; price: number; vat: number }[]) {
  const net = round2(lines.reduce((sum, l) => sum + l.qty * l.price, 0));
  const vat = round2(lines.reduce((sum, l) => sum + round2((l.qty * l.price * l.vat) / 100), 0));
  return { net, vat, gross: round2(net + vat) };
}

export const orderTotal = (order: Order) => linesTotal(order.lines);

export function invoicePaid(db: Db, invoice: Invoice) {
  return round2(
    db.payments.flatMap((p) => p.allocations).filter((a) => a.invoiceId === invoice.id).reduce((s, a) => s + a.amount, 0),
  );
}

export const invoiceCredited = (db: Db, invoice: Invoice) =>
  round2((db.creditNotes ?? []).filter((c) => c.invoiceId === invoice.id).reduce((s, c) => s + c.total, 0));

export function invoiceOpen(db: Db, invoice: Invoice) {
  return round2(linesTotal(invoice.lines).gross - invoicePaid(db, invoice) - invoiceCredited(db, invoice));
}

export function invoiceStatus(db: Db, invoice: Invoice, today: string) {
  const open = invoiceOpen(db, invoice);
  if (open <= 0) return "Paid";
  if (invoice.dueDate < today) return "Overdue";
  return invoicePaid(db, invoice) > 0 ? "Partially Paid" : "Open";
}

export const paymentUnallocated = (payment: Db["payments"][number]) =>
  round2(payment.amount - payment.allocations.reduce((s, a) => s + a.amount, 0));

export function reservedQty(db: Db, productId: string, warehouseId: string) {
  return db.orders
    .filter((o) => o.kind === "sales" && o.warehouseId === warehouseId && (o.status === "Approved" || o.status === "Partial"))
    .flatMap((o) => o.lines)
    .filter((l) => l.productId === productId)
    .reduce((s, l) => s + l.qty - l.fulfilled, 0);
}

export const onHand = (db: Db, productId: string, warehouseId?: string) =>
  db.balances
    .filter((b) => b.productId === productId && (!warehouseId || b.warehouseId === warehouseId))
    .reduce((s, b) => s + b.qty, 0);

export const stockValue = (db: Db, warehouseId?: string) =>
  round2(
    db.balances.filter((b) => !warehouseId || b.warehouseId === warehouseId).reduce((s, b) => s + b.qty * b.avgCost, 0),
  );

export function lowStock(db: Db) {
  return db.products
    .filter((p) => p.active)
    .map((product) => ({ product, qty: onHand(db, product.id) }))
    .filter((row) => row.qty <= row.product.reorderLevel);
}

export function requirements(db: Db, order: ProductionOrder) {
  const bom = db.boms.find((b) => b.id === order.bomId);
  if (!bom) return [];
  return bom.components.map((component) => {
    const required = round4((component.qty / bom.outputQty) * order.qty);
    const balance = db.balances.find(
      (b) => b.productId === component.productId && b.warehouseId === order.warehouseId,
    );
    const available = balance?.qty ?? 0;
    const avgCost = balance?.avgCost ?? 0;
    return {
      productId: component.productId,
      required,
      available,
      shortage: round4(Math.max(0, required - available)),
      plannedCost: round2(required * avgCost),
    };
  });
}

export function leaveBalance(db: Db, employee: Employee) {
  const own = db.leaves.filter((l) => l.employeeId === employee.id && l.type === "Annual");
  const used = own.filter((l) => l.status === "Approved").reduce((s, l) => s + l.days, 0);
  const pending = own.filter((l) => l.status === "Pending").reduce((s, l) => s + l.days, 0);
  return { entitlement: employee.leaveEntitlement, used, pending, remaining: employee.leaveEntitlement - used };
}

/** Weekdays in the range, excluding public holidays. */
export function workdays(start: string, end: string) {
  let count = 0;
  const cursor = new Date(`${start}T12:00:00`);
  const last = new Date(`${end}T12:00:00`);
  while (cursor <= last) {
    if (cursor.getDay() !== 0 && cursor.getDay() !== 6 && !isHoliday(cursor.toLocaleDateString("sv-SE"))) count += 1;
    cursor.setDate(cursor.getDate() + 1);
  }
  return count;
}

/** Demo parameters: not a real tax or social-security calculation. */
export const PAYROLL_DEMO = { overtimeMultiplier: 1.5, monthlyHours: 225, deductionRate: 0.15 };

export function payrollDraft(db: Db, employee: Employee, period: string) {
  const entries = db.timeEntries.filter((t) => t.employeeId === employee.id && t.date.startsWith(period));
  if (entries.length === 0) {
    return { ok: false as const, reason: "No time entries for this period" };
  }
  const hours = entries.reduce((s, t) => s + t.hours, 0);
  const overtime = entries.reduce((s, t) => s + t.overtime, 0);
  const hourly = employee.salary / PAYROLL_DEMO.monthlyHours;
  const overtimePay = round2(overtime * hourly * PAYROLL_DEMO.overtimeMultiplier);
  const gross = round2(employee.salary + overtimePay);
  const deduction = round2(gross * PAYROLL_DEMO.deductionRate);
  return { ok: true as const, hours, overtime, overtimePay, gross, deduction, net: round2(gross - deduction) };
}

export const activeObservations = (db: Db) => db.observations.filter((o) => !o.replacedBy);

export const allocatedQty = (db: Db, observationId: string) =>
  round4(db.allocations.filter((a) => a.observationId === observationId).reduce((s, a) => s + a.qty, 0));

export type Indicator =
  | { target: string; label: string; ok: true; value: number; unit: string; estimated: boolean; formula: string }
  | { target: string; label: string; ok: false; reason: string };

export function energyIndicators(db: Db): Indicator[] {
  const activeIds = new Set(activeObservations(db).map((o) => o.id));
  const allocationsFor = (type: string, target: string) =>
    db.allocations.filter((a) => a.targetType === type && a.target === target && activeIds.has(a.observationId));
  const isEstimated = (ids: string[]) =>
    ids.some((id) => db.observations.find((o) => o.id === id)?.status === "Estimated");

  const production: Indicator[] = db.productionOrders.map((order) => {
    const label = `${order.id} · ${productName(db, order.productId)}`;
    const rows = allocationsFor("Production", order.id);
    if (!order.result || order.result.good <= 0) return { target: order.id, label, ok: false, reason: "No valid production output" };
    if (rows.length === 0) return { target: order.id, label, ok: false, reason: "No energy allocated" };
    const total = rows.reduce((s, a) => s + a.qty, 0);
    return {
      target: order.id,
      label,
      ok: true,
      value: round4(total / order.result.good),
      unit: "kWh/unit",
      estimated: isEstimated(rows.map((r) => r.observationId)),
      formula: `${total} kWh ÷ ${order.result.good} units`,
    };
  });

  const shipments: Indicator[] = db.orders
    .filter((o) => o.kind === "sales")
    .flatMap((o) => o.fulfilments)
    .map((shipment) => {
      const label = `${shipment.id} · shipment`;
      const rows = allocationsFor("Shipment", shipment.id);
      const units = shipment.lines.reduce((s, l) => s + l.qty, 0);
      if (rows.length === 0) return { target: shipment.id, label, ok: false as const, reason: "No fuel allocated" };
      const total = rows.reduce((s, a) => s + a.qty, 0);
      return {
        target: shipment.id,
        label,
        ok: true as const,
        value: round4(total / units),
        unit: "L/unit",
        estimated: isEstimated(rows.map((r) => r.observationId)),
        formula: `${total} L ÷ ${units} units`,
      };
    });

  return [...production, ...shipments];
}
