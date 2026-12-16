import { round2, round4 } from "@/lib/format";
import { invoiceOpen, linesTotal, onHand } from "@/data/selectors";
import type { Account, Db, OrderKind } from "@/data/types";

const DAY = 86_400_000;
export const daysBetween = (from: string, to: string) =>
  Math.round((new Date(`${to}T12:00:00`).getTime() - new Date(`${from}T12:00:00`).getTime()) / DAY);
export const addDays = (iso: string, days: number) => {
  const d = new Date(`${iso}T12:00:00`);
  d.setDate(d.getDate() + days);
  return d.toLocaleDateString("sv-SE");
};

/* Partner statement: invoices increase the balance, payments reduce it. */

export interface StatementRow {
  date: string;
  document: string;
  type: "Invoice" | "Collection" | "Payment" | "Credit note";
  debit: number;
  credit: number;
  balance: number;
  link?: string;
}

/** For a customer the balance is what they owe us; for a supplier it is what we owe them. */
export function partnerStatement(db: Db, partnerId: string, from = "", to = "9999-12-31") {
  const events = [
    ...db.invoices
      .filter((i) => i.partnerId === partnerId)
      .map((i) => ({ date: i.date, document: i.id, type: "Invoice" as const, amount: linesTotal(i.lines).gross, link: `/invoices/${i.id}` })),
    ...db.payments
      .filter((p) => p.partnerId === partnerId)
      .map((p) => ({ date: p.date, document: p.id, type: p.kind, amount: -p.amount, link: undefined as string | undefined })),
    ...(db.creditNotes ?? [])
      .filter((c) => c.partnerId === partnerId)
      .map((c) => ({ date: c.date, document: c.id, type: "Credit note" as const, amount: -c.total, link: `/invoices/${c.invoiceId}` })),
  ].sort((a, b) => a.date.localeCompare(b.date) || a.document.localeCompare(b.document));

  let balance = 0;
  let opening = 0;
  const rows: StatementRow[] = [];
  for (const e of events) {
    balance = round2(balance + e.amount);
    if (e.date < from) {
      opening = balance;
      continue;
    }
    if (e.date > to) continue;
    rows.push({ date: e.date, document: e.document, type: e.type, debit: e.amount > 0 ? e.amount : 0, credit: e.amount < 0 ? -e.amount : 0, balance, link: e.link });
  }
  const closing = rows.length ? rows[rows.length - 1].balance : opening;
  return { opening, rows, closing };
}

export const partnerBalance = (db: Db, partnerId: string) => partnerStatement(db, partnerId).closing;

/** Open sales orders not yet invoiced, gross. Used against the credit limit. */
export function openOrderExposure(db: Db, partnerId: string) {
  return round2(
    db.orders
      .filter((o) => o.kind === "sales" && o.partnerId === partnerId && ["Approved", "Partial", "Completed"].includes(o.status))
      .flatMap((o) => o.lines)
      .reduce((s, l) => s + (l.qty - l.invoiced) * l.price * (1 + l.vat / 100), 0),
  );
}

/* Ageing of open invoices by days past due. */

export const AGING_BUCKETS = ["Not due", "1–30", "31–60", "61–90", "90+"] as const;
export type AgingBucket = (typeof AGING_BUCKETS)[number];

export function agingBucket(dueDate: string, today: string): AgingBucket {
  const late = daysBetween(dueDate, today);
  if (late <= 0) return "Not due";
  if (late <= 30) return "1–30";
  if (late <= 60) return "31–60";
  if (late <= 90) return "61–90";
  return "90+";
}

export function agingReport(db: Db, kind: OrderKind, today: string) {
  const byPartner = new Map<string, Record<AgingBucket, number>>();
  for (const invoice of db.invoices.filter((i) => i.kind === kind)) {
    const open = invoiceOpen(db, invoice);
    if (open <= 0) continue;
    const row = byPartner.get(invoice.partnerId) ?? Object.fromEntries(AGING_BUCKETS.map((b) => [b, 0])) as Record<AgingBucket, number>;
    const bucket = agingBucket(invoice.dueDate, today);
    row[bucket] = round2(row[bucket] + open);
    byPartner.set(invoice.partnerId, row);
  }
  return [...byPartner.entries()].map(([partnerId, buckets]) => ({
    partnerId,
    buckets,
    total: round2(AGING_BUCKETS.reduce((s, b) => s + buckets[b], 0)),
  }));
}

/* VAT summary per month and rate: output VAT from sales, deductible VAT from purchases. */

export function vatSummary(db: Db) {
  const rows = new Map<string, { period: string; rate: number; salesNet: number; outputVat: number; purchaseNet: number; inputVat: number }>();
  for (const invoice of db.invoices) {
    for (const line of invoice.lines) {
      const period = invoice.date.slice(0, 7);
      const key = `${period}|${line.vat}`;
      const row = rows.get(key) ?? { period, rate: line.vat, salesNet: 0, outputVat: 0, purchaseNet: 0, inputVat: 0 };
      const net = round2(line.qty * line.price);
      const vat = round2((net * line.vat) / 100);
      if (invoice.kind === "sales") {
        row.salesNet = round2(row.salesNet + net);
        row.outputVat = round2(row.outputVat + vat);
      } else {
        row.purchaseNet = round2(row.purchaseNet + net);
        row.inputVat = round2(row.inputVat + vat);
      }
      rows.set(key, row);
    }
  }
  // Credit notes reduce output VAT in the month they are issued.
  for (const note of db.creditNotes ?? []) {
    for (const line of note.lines) {
      const period = note.date.slice(0, 7);
      const key = `${period}|${line.vat}`;
      const row = rows.get(key) ?? { period, rate: line.vat, salesNet: 0, outputVat: 0, purchaseNet: 0, inputVat: 0 };
      const net = round2(line.qty * line.price);
      row.salesNet = round2(row.salesNet - net);
      row.outputVat = round2(row.outputVat - round2((net * line.vat) / 100));
      rows.set(key, row);
    }
  }
  return [...rows.values()].sort((a, b) => b.period.localeCompare(a.period) || a.rate - b.rate);
}

/* Cash forecast from open invoice due dates; overdue amounts fall into the first window. */

export function cashForecast(db: Db, today: string) {
  const windows = [30, 60, 90].map((days) => ({ days, until: addDays(today, days), inflow: 0, outflow: 0 }));
  const later = { inflow: 0, outflow: 0 };
  for (const invoice of db.invoices) {
    const open = invoiceOpen(db, invoice);
    if (open <= 0) continue;
    const target = windows.find((w) => invoice.dueDate <= w.until) ?? later;
    if (invoice.kind === "sales") target.inflow = round2(target.inflow + open);
    else target.outflow = round2(target.outflow + open);
  }
  let cumulative = 0;
  return {
    windows: windows.map((w, i) => {
      cumulative = round2(cumulative + w.inflow - w.outflow);
      return { ...w, from: i === 0 ? today : windows[i - 1].until, net: round2(w.inflow - w.outflow), cumulative };
    }),
    later,
    overdueIn: round2(db.invoices.filter((i) => i.kind === "sales" && i.dueDate < today).reduce((s, i) => s + invoiceOpen(db, i), 0)),
    overdueOut: round2(db.invoices.filter((i) => i.kind === "purchase" && i.dueDate < today).reduce((s, i) => s + invoiceOpen(db, i), 0)),
  };
}

/* Statements from the trial balance. */

export function accountBalances(db: Db, from = "", to = "9999-12-31") {
  return db.accounts.map((account) => {
    const lines = db.journals.filter((j) => j.date >= from && j.date <= to).flatMap((j) => j.lines).filter((l) => l.account === account.code);
    const debit = round2(lines.reduce((s, l) => s + l.debit, 0));
    const credit = round2(lines.reduce((s, l) => s + l.credit, 0));
    return { ...account, debit, credit, balance: round2(debit - credit) };
  });
}

type Balance = Account & { balance: number };

export function incomeStatement(balances: Balance[]) {
  const revenue = balances.filter((a) => a.type === "Revenue" && a.balance).map((a) => ({ ...a, amount: -a.balance }));
  const expense = balances.filter((a) => a.type === "Expense" && a.balance).map((a) => ({ ...a, amount: a.balance }));
  const totalRevenue = round2(revenue.reduce((s, a) => s + a.amount, 0));
  const totalExpense = round2(expense.reduce((s, a) => s + a.amount, 0));
  return { revenue, expense, totalRevenue, totalExpense, result: round2(totalRevenue - totalExpense) };
}

export function balanceSheet(balances: Balance[]) {
  const assets = balances.filter((a) => a.type === "Asset" && a.balance).map((a) => ({ ...a, amount: a.balance }));
  const liabilities = balances.filter((a) => a.type === "Liability" && a.balance).map((a) => ({ ...a, amount: -a.balance }));
  const result = incomeStatement(balances).result;
  const totalAssets = round2(assets.reduce((s, a) => s + a.amount, 0));
  const totalLiabilities = round2(liabilities.reduce((s, a) => s + a.amount, 0) + result);
  return { assets, liabilities, result, totalAssets, totalLiabilities, balanced: Math.abs(totalAssets - totalLiabilities) < 0.01 };
}

/* Stock ageing: days since the last movement of each product in each warehouse. */

export function stockAging(db: Db, today: string) {
  return db.balances
    .filter((b) => b.qty > 0)
    .map((b) => {
      const last = db.movements
        .filter((m) => m.productId === b.productId && m.warehouseId === b.warehouseId)
        .reduce((max, m) => (m.date > max ? m.date : max), "");
      const days = last ? daysBetween(last.slice(0, 10), today) : null;
      return { ...b, lastMovement: last, days, value: round2(b.qty * b.avgCost) };
    })
    .sort((a, b) => (b.days ?? 9999) - (a.days ?? 9999));
}

/** Suggested purchase quantity: up to twice the reorder level, minus stock on hand and already on order. */
export function reorderSuggestions(db: Db) {
  return db.products
    .filter((p) => p.active && p.type !== "Finished Good")
    .map((product) => {
      const stock = onHand(db, product.id);
      const onOrder = db.orders
        .filter((o) => o.kind === "purchase" && ["Draft", "Pending Approval", "Approved", "Partial"].includes(o.status))
        .flatMap((o) => o.lines)
        .filter((l) => l.productId === product.id)
        .reduce((s, l) => s + l.qty - l.fulfilled, 0);
      const suggested = Math.max(0, Math.ceil(product.reorderLevel * 2 - stock - onOrder));
      return { product, stock, onOrder, suggested };
    })
    .filter((r) => r.stock <= r.product.reorderLevel && r.suggested > 0);
}

/* Production cost: planned material cost against actual. */

export function productionCosts(db: Db) {
  return db.productionOrders
    .filter((o) => o.result)
    .map((o) => {
      const r = o.result!;
      const planned = round2(r.consumption.reduce((s, c) => s + c.planned * c.unitCost, 0));
      const actual = round2(r.consumption.reduce((s, c) => s + c.actual * c.unitCost, 0));
      const scrapCost = round2(r.rejected * r.unitCost);
      return { order: o, planned, actual, variance: round2(actual - planned), scrapCost, unitCost: r.unitCost, good: r.good, rejected: r.rejected };
    });
}

/* Energy per month and missing periods per source. */

export function energyTrend(db: Db) {
  const rows = new Map<string, { period: string; electricity: number; fuel: number; unknown: number }>();
  for (const o of db.observations.filter((x) => !x.replacedBy)) {
    const row = rows.get(o.period) ?? { period: o.period, electricity: 0, fuel: 0, unknown: 0 };
    if (o.qty === null) row.unknown += 1;
    else if (o.kind === "Electricity") row.electricity = round4(row.electricity + o.qty);
    else row.fuel = round4(row.fuel + o.qty);
    rows.set(o.period, row);
  }
  return [...rows.values()].sort((a, b) => a.period.localeCompare(b.period));
}

const monthOf = (iso: string) => iso.slice(0, 7);
const nextMonth = (period: string) => {
  const [y, m] = period.split("-").map(Number);
  return m === 12 ? `${y + 1}-01` : `${y}-${String(m + 1).padStart(2, "0")}`;
};

/** Electricity sources with no record for a month between their first record and last month. */
export function missingEnergyPeriods(db: Db, today: string) {
  const lastMonth = (() => {
    const [y, m] = monthOf(today).split("-").map(Number);
    return m === 1 ? `${y - 1}-12` : `${y}-${String(m - 1).padStart(2, "0")}`;
  })();
  const sources = new Map<string, Set<string>>();
  for (const o of db.observations.filter((x) => x.kind === "Electricity" && !x.replacedBy)) {
    const set = sources.get(o.source) ?? new Set<string>();
    set.add(monthOf(o.period));
    sources.set(o.source, set);
  }
  const missing: { source: string; period: string }[] = [];
  for (const [source, periods] of sources) {
    const first = [...periods].sort()[0];
    for (let p = first; p <= lastMonth; p = nextMonth(p)) if (!periods.has(p)) missing.push({ source, period: p });
  }
  return missing;
}

/** Last purchase price per product, taken from the newest purchase order line. */
export function lastPurchase(db: Db, productId: string) {
  const order = db.orders
    .filter((o) => o.kind === "purchase" && o.status !== "Rejected" && o.lines.some((l) => l.productId === productId))
    .sort((a, b) => b.date.localeCompare(a.date))[0];
  if (!order) return null;
  const line = order.lines.find((l) => l.productId === productId)!;
  return { partnerId: order.partnerId, price: line.price, vat: line.vat, date: order.date, orderId: order.id };
}

/** Purchase price history per product and supplier. */
export function supplierPrices(db: Db) {
  const rows = new Map<string, { productId: string; partnerId: string; last: number; lastDate: string; min: number; max: number; orders: number }>();
  for (const o of db.orders.filter((x) => x.kind === "purchase" && x.status !== "Rejected")) {
    for (const l of o.lines) {
      const key = `${l.productId}|${o.partnerId}`;
      const row = rows.get(key);
      if (!row) rows.set(key, { productId: l.productId, partnerId: o.partnerId, last: l.price, lastDate: o.date, min: l.price, max: l.price, orders: 1 });
      else {
        row.orders += 1;
        row.min = Math.min(row.min, l.price);
        row.max = Math.max(row.max, l.price);
        if (o.date >= row.lastDate) { row.last = l.price; row.lastDate = o.date; }
      }
    }
  }
  return [...rows.values()];
}

/* Multi-level material requirements: a short component that has its own active recipe is exploded into its materials. */

export interface ExplodedRow { key: string; level: number; productId: string; required: number; available: number; shortage: number; makeable: boolean }

export function explodeRequirements(db: Db, productId: string, qty: number, warehouseId: string, level = 0, path = ""): ExplodedRow[] {
  const bom = db.boms.find((b) => b.productId === productId && b.active);
  if (!bom || level > 5 || path.includes(`/${productId}/`)) return [];
  const used = new Map<string, number>();
  return bom.components.flatMap((c) => {
    const required = round4((c.qty / bom.outputQty) * qty);
    const available = Math.max(0, onHand(db, c.productId, warehouseId) - (used.get(c.productId) ?? 0));
    used.set(c.productId, (used.get(c.productId) ?? 0) + required);
    const shortage = round4(Math.max(0, required - available));
    const makeable = db.boms.some((b) => b.productId === c.productId && b.active);
    const row: ExplodedRow = { key: `${path}/${productId}/${c.productId}`, level, productId: c.productId, required, available, shortage, makeable };
    return [row, ...(shortage > 0 && makeable ? explodeRequirements(db, c.productId, shortage, warehouseId, level + 1, `${path}/${productId}/`) : [])];
  });
}

/* Bank reconciliation: statement lines are matched to recorded bank payments by signed amount and a date window. */

export interface StatementLine { index: number; date: string; description: string; amount: number }

/** Parses a bank CSV with date, description and amount columns (comma or semicolon; decimal comma accepted). */
export function parseBankCsv(text: string): { lines: StatementLine[]; errors: string[] } {
  const rows = text.replace(/^\uFEFF/, "").split(/\r?\n/).filter((r) => r.trim());
  const errors: string[] = [];
  const lines: StatementLine[] = [];
  const sep = rows[0]?.includes(";") ? ";" : ",";
  rows.forEach((row, i) => {
    const cells = row.split(sep).map((c) => c.trim().replace(/^"|"$/g, ""));
    if (i === 0 && !/\d/.test(cells[0] ?? "")) return; // header
    const [rawDate, description = "", rawAmount = ""] = cells;
    const iso = /^\d{4}-\d{2}-\d{2}$/.test(rawDate) ? rawDate : rawDate.replace(/^(\d{2})[./](\d{2})[./](\d{4})$/, "$3-$2-$1");
    const normalized = sep === ";" ? rawAmount.replace(/\./g, "").replace(",", ".") : rawAmount.replace(/,/g, "");
    const amount = Number(normalized);
    if (!/^\d{4}-\d{2}-\d{2}$/.test(iso) || !Number.isFinite(amount) || amount === 0) {
      errors.push(`Row ${i + 1}: expected date, description, amount`);
      return;
    }
    lines.push({ index: i + 1, date: iso, description, amount: round2(amount) });
  });
  return { lines, errors };
}

export function reconcile(db: Db, lines: StatementLine[], windowDays = 3) {
  const used = new Set<string>();
  const bank = db.payments.filter((p) => p.method === "Bank");
  const matches = lines.map((line) => {
    const candidate = bank.find((p) => !used.has(p.id) && round2(p.kind === "Collection" ? p.amount : -p.amount) === line.amount && Math.abs(daysBetween(p.date, line.date)) <= windowDays);
    if (candidate) used.add(candidate.id);
    return { line, payment: candidate ?? null };
  });
  const unrecorded = bank.filter((p) => !used.has(p.id) && lines.length > 0 && p.date >= lines.reduce((m, l) => (l.date < m ? l.date : m), lines[0].date) && p.date <= lines.reduce((m, l) => (l.date > m ? l.date : m), lines[0].date));
  return { matches, unrecorded };
}

/* Budget and cost centers */

/** Budget against posted amounts for one month. Revenue counts credits, other accounts count debits. */
export function budgetVsActual(db: Db, period: string) {
  const from = `${period}-01`;
  const to = `${period}-31`;
  const balances = accountBalances(db, from, to);
  return balances
    .map((a) => {
      const line = db.budgets.find((b) => b.account === a.code && b.period === period);
      const budget = line?.amount ?? 0;
      const actual = a.type === "Revenue" ? round2(a.credit - a.debit) : round2(a.debit - a.credit);
      return { code: a.code, name: a.name, type: a.type, budgeted: !!line, budget, actual, variance: round2(actual - budget), used: budget ? round2((actual / budget) * 100) : null };
    })
    .filter((r) => r.budgeted || ((r.type === "Expense" || r.type === "Revenue") && r.actual));
}

/** Net debit per cost center and account in a date range; lines without a cost center are left out. */
export function costCenterReport(db: Db, from = "", to = "9999-12-31") {
  const rows = new Map<string, { costCenter: string; account: string; debit: number; credit: number }>();
  db.journals
    .filter((j) => j.date >= from && j.date <= to)
    .forEach((j) => j.lines.filter((l) => l.costCenter).forEach((l) => {
      const key = `${l.costCenter}|${l.account}`;
      const row = rows.get(key) ?? { costCenter: l.costCenter!, account: l.account, debit: 0, credit: 0 };
      row.debit = round2(row.debit + l.debit);
      row.credit = round2(row.credit + l.credit);
      rows.set(key, row);
    }));
  return [...rows.values()].map((r) => ({ ...r, net: round2(r.debit - r.credit) })).sort((a, b) => a.costCenter.localeCompare(b.costCenter) || a.account.localeCompare(b.account));
}
