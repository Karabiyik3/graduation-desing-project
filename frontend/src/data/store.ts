import { useSyncExternalStore } from "react";
import { round2, round4 } from "@/lib/format";
import { LIVE } from "@/lib/mode";
import { emptyDb, live } from "@/data/live";
import { can, type Permission } from "@/data/permissions";
import { createBaseDb, PERSONAS } from "@/data/seed";
import {
  allocatedQty,
  invoiceOpen,
  leaveBalance,
  linesTotal,
  paymentUnallocated,
  workdays,
} from "@/data/selectors";
import { openOrderExposure, partnerBalance } from "@/data/reports";
import type {
  Actor,
  Bom,
  Db,
  Employee,
  JournalLine,
  MovementType,
  Order,
  OrderKind,
  Partner,
  Product,
  Role,
  Warehouse,
  ProductionPlan,
  WorkCenter,
  Attachment,
} from "@/data/types";

/**
 * Demo data layer that runs only in browser memory. The rules exist to demonstrate UI
 * behaviour; real authorisation, transaction and idempotency checks belong to the backend.
 */
export class DomainError extends Error {}

let db: Db = LIVE ? emptyDb() : createBaseDb();
let actor: Actor = PERSONAS.admin;
let clock: string | null = null;
const listeners = new Set<() => void>();

const notify = () => listeners.forEach((listener) => listener());
const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => listeners.delete(listener);
};

export const useDb = () => useSyncExternalStore(subscribe, () => db);
export const setActor = (next: Actor) => {
  actor = next;
};
/** Publishes the snapshot loaded from the API in live mode. */
export const replaceDb = (next: Db) => {
  db = next;
  notify();
};
export const today = () => clock ?? new Date().toLocaleDateString("sv-SE");
const nowIso = () => (clock ? `${clock}T09:30:00` : new Date().toISOString());

function next(d: Db, prefix: string, pad = 4) {
  d.seq[prefix] = (d.seq[prefix] ?? 0) + 1;
  return `${prefix}-${String(d.seq[prefix]).padStart(pad, "0")}`;
}

function auditEntry(action: string, reference: string, outcome: "Success" | "Rejected", detail: string) {
  return {
    id: crypto.randomUUID(),
    at: nowIso(),
    actor: actor.name,
    role: actor.role,
    action,
    reference,
    outcome,
    detail,
    correlationId: crypto.randomUUID(),
  };
}

/** Works on a draft copy; on error the draft is discarded and nothing is committed. */
function command(permission: Permission | null, action: string, fn: (d: Db) => string, reference = "—") {
  try {
    if (permission && !can(actor.role, permission)) {
      throw new DomainError("You are not authorised to perform this action.");
    }
    const draft = structuredClone(db);
    const ref = fn(draft);
    draft.audit.unshift(auditEntry(action, ref, "Success", ""));
    db = draft;
    notify();
    return ref;
  } catch (error) {
    if (error instanceof DomainError) {
      db = { ...db, audit: [auditEntry(action, reference, "Rejected", error.message), ...db.audit] };
      notify();
    }
    throw error;
  }
}

function find<T>(value: T | undefined, label: string): T {
  if (value === undefined) throw new DomainError(`${label} not found.`);
  return value;
}

function positive(value: number, label: string) {
  if (!Number.isFinite(value) || value <= 0) throw new DomainError(`${label} must be greater than zero.`);
}

function stockAccount(d: Db, productId: string) {
  const type = find(d.products.find((p) => p.id === productId), "Product").type;
  return type === "Raw Material" ? "150" : type === "Finished Good" ? "152" : "153";
}

function balanceOf(d: Db, productId: string, warehouseId: string) {
  let balance = d.balances.find((b) => b.productId === productId && b.warehouseId === warehouseId);
  if (!balance) {
    balance = { productId, warehouseId, qty: 0, avgCost: 0 };
    d.balances.push(balance);
  }
  return balance;
}

function stockIn(d: Db, type: MovementType, productId: string, warehouseId: string, qty: number, unitCost: number, source: string) {
  const balance = balanceOf(d, productId, warehouseId);
  const total = balance.qty + qty;
  balance.avgCost = round4((balance.qty * balance.avgCost + qty * unitCost) / total);
  balance.qty = round4(total);
  d.movements.unshift({ id: next(d, "HRK"), date: today(), type, productId, warehouseId, qty, unitCost, source });
}

function stockOut(d: Db, type: MovementType, productId: string, warehouseId: string, qty: number, source: string) {
  const balance = balanceOf(d, productId, warehouseId);
  if (balance.qty < qty) {
    const name = d.products.find((p) => p.id === productId)?.name ?? productId;
    throw new DomainError(`Insufficient stock for ${name}: available ${balance.qty}, requested ${qty}.`);
  }
  balance.qty = round4(balance.qty - qty);
  d.movements.unshift({ id: next(d, "HRK"), date: today(), type, productId, warehouseId, qty, unitCost: balance.avgCost, source });
  return balance.avgCost;
}

function postJournal(d: Db, description: string, source: string, rawLines: JournalLine[], reversalOf?: string) {
  const lines = rawLines
    .map((l) => ({ ...l, debit: round2(l.debit), credit: round2(l.credit) }))
    .filter((l) => l.debit !== 0 || l.credit !== 0);
  const debit = round2(lines.reduce((s, l) => s + l.debit, 0));
  const credit = round2(lines.reduce((s, l) => s + l.credit, 0));
  if (lines.length < 2) throw new DomainError("A journal entry needs at least two lines.");
  if (debit !== credit) throw new DomainError(`Unbalanced entry: debit ${debit}, credit ${credit}.`);
  const id = next(d, "YEV");
  d.journals.unshift({ id, date: today(), description, source, lines, reversalOf });
  return id;
}

/* Master data */

export function saveProduct(input: Product, isNew: boolean) {
  if (LIVE) return live.saveProduct(input, isNew);
  return command("catalog.write", "Save product", (d) => {
    if (isNew && d.products.some((p) => p.id === input.id)) throw new DomainError("This product code is already in use.");
    if (isNew) d.products.push(input);
    else Object.assign(find(d.products.find((p) => p.id === input.id), "Product"), input);
    return input.id;
  }, input.id);
}

export function saveWarehouse(input: Warehouse, isNew: boolean) {
  if (LIVE) return live.saveWarehouse(input, isNew);
  return command("catalog.write", "Save warehouse", (d) => {
    if (isNew && d.warehouses.some((w) => w.id === input.id)) throw new DomainError("This warehouse code is already in use.");
    if (!input.active && d.balances.some((b) => b.warehouseId === input.id && b.qty > 0)) {
      throw new DomainError("A warehouse that holds stock cannot be deactivated.");
    }
    if (isNew) d.warehouses.push(input);
    else Object.assign(find(d.warehouses.find((w) => w.id === input.id), "Warehouse"), input);
    return input.id;
  }, input.id);
}

export function savePartner(input: Omit<Partner, "id"> & { id?: string }) {
  if (LIVE) return live.savePartner(input, db.partners);
  return command("partners.write", "Save partner", (d) => {
    if (input.id) {
      Object.assign(find(d.partners.find((p) => p.id === input.id), "Partner"), input);
      return input.id;
    }
    const prefix = input.kind === "Customer" ? "MUS" : "TED";
    const count = d.partners.filter((p) => p.kind === input.kind).length;
    d.seq[prefix] = Math.max(d.seq[prefix] ?? 0, count);
    const id = next(d, prefix, 3);
    d.partners.push({ ...input, id });
    return id;
  });
}

export function updateUser(id: string, patch: { role?: Role; active?: boolean }) {
  if (LIVE) return live.updateUser(id, patch, db.users);
  return command("users.manage", "Update user", (d) => {
    const user = find(d.users.find((u) => u.id === id), "User");
    if (user.email === actor.email) throw new DomainError("You cannot change your own role or status.");
    Object.assign(user, patch);
    return id;
  }, id);
}

/* Stock */

export function applyMovement(input: {
  type: "In" | "Out" | "Transfer";
  productId: string;
  warehouseId: string;
  toWarehouseId?: string;
  qty: number;
  unitCost?: number;
  reason: string;
}) {
  if (LIVE) return live.applyMovement(input);
  return command("stock.move", `Stock ${input.type.toLowerCase()}`, (d) => {
    positive(input.qty, "Quantity");
    const account = stockAccount(d, input.productId);
    const source = input.reason || "Manual movement";
    if (input.type === "In") {
      const cost = input.unitCost ?? 0;
      positive(cost, "Unit cost");
      stockIn(d, "In", input.productId, input.warehouseId, input.qty, cost, source);
      postJournal(d, `Stock in · ${source}`, source, [
        { account, debit: input.qty * cost, credit: 0 },
        { account: "500", debit: 0, credit: input.qty * cost },
      ]);
    } else if (input.type === "Out") {
      const cost = stockOut(d, "Out", input.productId, input.warehouseId, input.qty, source);
      postJournal(d, `Stock out · ${source}`, source, [
        { account: "770", debit: input.qty * cost, credit: 0 },
        { account, debit: 0, credit: input.qty * cost },
      ]);
    } else {
      if (!input.toWarehouseId || input.toWarehouseId === input.warehouseId) {
        throw new DomainError("Choose a different target warehouse for the transfer.");
      }
      const cost = stockOut(d, "Transfer Out", input.productId, input.warehouseId, input.qty, source);
      stockIn(d, "Transfer In", input.productId, input.toWarehouseId, input.qty, cost, source);
    }
    return d.movements[0].id;
  }, input.productId);
}

/* Orders and fulfilment */

export function createOrder(input: {
  kind: OrderKind;
  partnerId: string;
  warehouseId: string;
  note: string;
  quote?: boolean;
  validUntil?: string;
  currency?: string;
  exchangeRate?: number;
  lines: { productId: string; qty: number; price: number; vat: number }[];
}) {
  if (LIVE) return live.createOrder(input);
  if (input.currency && input.currency !== "TRY" && !(input.exchangeRate && input.exchangeRate > 0)) throw new DomainError("Give a positive exchange rate for a foreign currency.");
  if (input.validUntil && !input.quote) throw new DomainError("Only a sales quote has a validity date.");
  if (input.validUntil && input.validUntil < today()) throw new DomainError("A quote must be valid until today or later.");
  if (input.quote && input.kind !== "sales") throw new DomainError("Only sales orders can start as a quote.");
  return command(input.kind === "sales" ? "sales.write" : "purchase.write", input.kind === "sales" ? "Create sales order" : "Create purchase draft", (d) => {
    if (input.lines.length === 0) throw new DomainError("Add at least one line.");
    if (new Set(input.lines.map((l) => l.productId)).size !== input.lines.length) {
      throw new DomainError("The same product cannot appear on more than one line.");
    }
    for (const line of input.lines) {
      positive(line.qty, "Quantity");
      positive(line.price, "Unit price");
      if (!find(d.products.find((p) => p.id === line.productId), "Product").active) {
        throw new DomainError("An inactive product cannot be added to an order.");
      }
    }
    if (input.kind === "sales" && !input.quote) ensureCredit(d, input.partnerId, linesTotal(input.lines).gross);
    const id = next(d, input.kind === "sales" ? "SAT" : "SAS");
    const { quote, validUntil, currency, exchangeRate, ...fields } = input;
    d.orders.unshift({
      ...fields,
      id,
      date: today(),
      status: input.kind === "sales" ? (quote ? "Quote" : "Approved") : "Draft",
      version: 1,
      createdBy: actor.name,
      lines: input.lines.map((l) => ({ ...l, fulfilled: 0, invoiced: 0 })),
      decisions: [],
      fulfilments: [],
      returns: [],
      validUntil: quote ? validUntil : undefined,
      currency: currency ?? "TRY",
      exchangeRate: currency && currency !== "TRY" ? exchangeRate : 1,
    });
    return id;
  });
}

/** Open receivable plus uninvoiced accepted orders plus the new amount must stay within the customer's limit. */
function ensureCredit(d: Db, partnerId: string, additional: number, excludeOrder?: string) {
  const partner = d.partners.find((p) => p.id === partnerId);
  if (!partner?.creditLimit) return;
  const exposure = round2(partnerBalance(d, partnerId) + openOrderExposure({ ...d, orders: d.orders.filter((o) => o.id !== excludeOrder) }, partnerId) + additional);
  if (exposure > partner.creditLimit) {
    throw new DomainError(`The customer's credit limit of ${partner.creditLimit.toFixed(2)} TRY would be exceeded (exposure ${exposure.toFixed(2)} TRY).`);
  }
}

export function cancelOrder(id: string, expectedVersion: number, reason: string) {
  if (LIVE) return live.cancelOrder(id, expectedVersion, reason);
  const order0 = db.orders.find((o) => o.id === id);
  return command(order0?.kind === "purchase" ? "purchase.write" : "sales.write", "Cancel order", (d) => {
    const order = getOrder(d, id);
    assertVersion(order, expectedVersion);
    if (!reason.trim()) throw new DomainError("A reason for cancellation is required.");
    if (!["Quote", "Draft", "Approved", "Pending Approval"].includes(order.status) || order.fulfilments.length > 0) {
      throw new DomainError("Only an open order without deliveries or receipts can be cancelled.");
    }
    order.status = "Cancelled";
    order.cancelReason = reason.trim();
    order.version += 1;
    return id;
  }, id);
}

export function confirmQuote(id: string, expectedVersion: number) {
  if (LIVE) return live.confirmQuote(id, expectedVersion);
  return command("sales.write", "Convert quote to order", (d) => {
    const order = getOrder(d, id);
    assertVersion(order, expectedVersion);
    if (order.kind !== "sales" || order.status !== "Quote") throw new DomainError("Only a sales quote can be converted.");
    if (order.validUntil && order.validUntil < today()) throw new DomainError("The quote has expired; create a new quote.");
    ensureCredit(d, order.partnerId, linesTotal(order.lines).gross, order.id);
    order.status = "Approved";
    order.version += 1;
    return id;
  }, id);
}

/** Returns delivered/received goods that are not invoiced yet; stock and accounting are reversed together. */
export function returnOrder(id: string, quantities: Record<string, number>, reason: string) {
  if (LIVE) return live.returnOrder(getOrder(db, id), quantities, reason);
  return command(null, "Return goods", (d) => {
    const order = getOrder(d, id);
    if (!can(actor.role, order.kind === "sales" ? "sales.deliver" : "purchase.receive")) throw new DomainError("You are not authorised to perform this action.");
    if (!reason.trim()) throw new DomainError("A return reason is required.");
    const entries = order.lines.filter((l) => (quantities[l.productId] ?? 0) > 0);
    if (entries.length === 0) throw new DomainError("Enter a quantity on at least one line.");
    const docId = next(d, order.kind === "sales" ? "SIA" : "AIA");
    const journal: JournalLine[] = [];
    for (const line of entries) {
      const amount = quantities[line.productId];
      if (amount > line.fulfilled - line.invoiced) throw new DomainError(`${line.productId}: only delivered or received, not yet invoiced quantity can be returned.`);
      const account = stockAccount(d, line.productId);
      if (order.kind === "sales") {
        const shipped = order.fulfilments.flatMap((f) => f.lines).filter((l) => l.productId === line.productId);
        const qtyOut = shipped.reduce((s, l) => s + l.qty, 0);
        const unitCost = qtyOut ? round4(shipped.reduce((s, l) => s + l.qty * l.unitCost, 0) / qtyOut) : 0;
        stockIn(d, "In", line.productId, order.warehouseId, amount, unitCost, docId);
        journal.push({ account, debit: amount * unitCost, credit: 0 }, { account: "621", debit: 0, credit: amount * unitCost });
      } else {
        const cost = stockOut(d, "Out", line.productId, order.warehouseId, amount, docId);
        journal.push({ account: "329", debit: amount * cost, credit: 0 }, { account, debit: 0, credit: amount * cost });
      }
      line.fulfilled = round4(line.fulfilled - amount);
    }
    postJournal(d, `Return · ${order.id}`, docId, journal);
    order.returns.push({ id: docId, date: today(), reason: reason.trim(), lines: entries.map((l) => ({ productId: l.productId, qty: quantities[l.productId] })) });
    if (order.status === "Completed") order.status = order.lines.some((l) => l.fulfilled > 0) ? "Partial" : "Approved";
    order.version += 1;
    return docId;
  }, id);
}

function getOrder(d: Db, id: string) {
  return find(d.orders.find((o) => o.id === id), "Order");
}

function assertVersion(order: Order, expected: number) {
  if (order.version !== expected) {
    throw new DomainError("The record changed after you opened it. Review the latest version and try again.");
  }
}

export function submitPurchase(id: string, expectedVersion: number) {
  if (LIVE) return live.submitPurchase(id, expectedVersion);
  return command("purchase.write", "Submit purchase for approval", (d) => {
    const order = getOrder(d, id);
    assertVersion(order, expectedVersion);
    if (order.status !== "Draft") throw new DomainError("Only drafts can be submitted.");
    order.status = "Pending Approval";
    order.version += 1;
    return id;
  }, id);
}

export function decidePurchase(id: string, decision: "Approved" | "Rejected", note: string, expectedVersion: number) {
  if (LIVE) return live.decidePurchase(id, decision, note, expectedVersion);
  return command("purchase.decide", `Purchase decision: ${decision}`, (d) => {
    const order = getOrder(d, id);
    assertVersion(order, expectedVersion);
    if (order.status !== "Pending Approval") throw new DomainError("This order is not awaiting a decision.");
    if (decision === "Rejected" && !note.trim()) throw new DomainError("A reason for rejection is required.");
    order.status = decision;
    order.version += 1;
    order.decisions.push({ at: nowIso(), by: actor.name, decision, note });
    return id;
  }, id);
}

export function fulfilOrder(id: string, quantities: Record<string, number>, lots: Record<string, string> = {}) {
  if (LIVE) return live.fulfilOrder(getOrder(db, id), quantities, lots);
  return command(null, "Delivery or goods receipt", (d) => {
    const order = getOrder(d, id);
    if (!can(actor.role, order.kind === "sales" ? "sales.deliver" : "purchase.receive")) {
      throw new DomainError("You are not authorised to perform this action.");
    }
    if (order.status !== "Approved" && order.status !== "Partial") {
      throw new DomainError("The order is not in a valid state for this action.");
    }
    const entries = order.lines.filter((l) => (quantities[l.productId] ?? 0) > 0);
    if (entries.length === 0) throw new DomainError("Enter a quantity on at least one line.");

    const docId = next(d, order.kind === "sales" ? "TES" : "KAB");
    const lines = [];
    const journal: JournalLine[] = [];
    for (const line of entries) {
      const amount = quantities[line.productId];
      if (line.fulfilled + amount > line.qty) {
        throw new DomainError(`${line.productId}: cannot process more than the remaining ${line.qty - line.fulfilled}.`);
      }
      const account = stockAccount(d, line.productId);
      let unitCost = line.price;
      if (order.kind === "sales") {
        unitCost = stockOut(d, "Out", line.productId, order.warehouseId, amount, docId);
        journal.push({ account: "621", debit: amount * unitCost, credit: 0 }, { account, debit: 0, credit: amount * unitCost });
      } else {
        stockIn(d, "In", line.productId, order.warehouseId, amount, unitCost, docId);
        journal.push({ account, debit: amount * unitCost, credit: 0 }, { account: "329", debit: 0, credit: amount * unitCost });
      }
      line.fulfilled = round4(line.fulfilled + amount);
      lines.push({ productId: line.productId, qty: amount, unitCost, lot: lots[line.productId]?.trim() || undefined });
    }
    postJournal(d, `${order.kind === "sales" ? "Delivery" : "Goods receipt"} · ${order.id}`, docId, journal);
    order.fulfilments.push({ id: docId, date: today(), by: actor.name, lines });
    order.status = order.lines.every((l) => l.fulfilled >= l.qty) ? "Completed" : "Partial";
    order.version += 1;
    return docId;
  }, id);
}

/* Purchase requests, work centers, quality, budgets, attachments */

const requester = (role: Role) => role === "employee" || ["stock.read", "production.write", "purchase.write"].some((p) => can(role, p as Permission));

export function createPurchaseRequest(productId: string, quantity: number, reason: string) {
  if (LIVE) return live.createPurchaseRequest(productId, quantity, reason);
  if (!requester(actor.role)) throw new DomainError("You are not authorised to perform this action.");
  return command(null, "Purchase request", (d) => {
    positive(quantity, "Quantity");
    if (!reason.trim()) throw new DomainError("Give a reason for the request.");
    if (!find(d.products.find((p) => p.id === productId), "Product").active) throw new DomainError("The product is inactive.");
    const id = next(d, "TLP");
    d.purchaseRequests.unshift({ id, productId, qty: quantity, reason: reason.trim(), status: "Open", date: today(), requestedBy: actor.name, version: 1 });
    return id;
  });
}

/** Groups open requests into one draft purchase order for a supplier; prices are per stock unit in TRY. */
export function orderPurchaseRequests(ids: string[], supplierId: string, prices: Record<string, number>) {
  if (LIVE) return live.orderPurchaseRequests(ids, supplierId, prices, db.purchaseRequests);
  return command("purchase.write", "Order purchase requests", (d) => {
    if (ids.length === 0) throw new DomainError("Choose at least one request.");
    const rows = ids.map((id) => find(d.purchaseRequests.find((r) => r.id === id), "Request"));
    if (rows.some((r) => r.status !== "Open")) throw new DomainError("Only an open request can be ordered.");
    const byProduct = new Map<string, number>();
    rows.forEach((r) => byProduct.set(r.productId, round4((byProduct.get(r.productId) ?? 0) + r.qty)));
    const lines = [...byProduct].map(([productId, qty]) => {
      positive(prices[productId] ?? 0, "Unit price");
      return { productId, qty, price: prices[productId], vat: 20, fulfilled: 0, invoiced: 0 };
    });
    const warehouseId = d.warehouses.find((w) => w.id === "DEP-URT")?.id ?? d.warehouses.find((w) => w.active)?.id ?? "";
    const orderId = next(d, "SAS");
    d.orders.unshift({
      id: orderId, kind: "purchase", partnerId: supplierId, warehouseId, date: today(), status: "Draft", version: 1, createdBy: actor.name,
      note: `From requests ${rows.map((r) => r.id).join(", ")}`, lines, decisions: [], fulfilments: [], returns: [], currency: "TRY", exchangeRate: 1,
    });
    rows.forEach((r) => { r.status = "Ordered"; r.orderId = orderId; r.version += 1; });
    return orderId;
  });
}

export function rejectPurchaseRequest(id: string, expectedVersion: number, reason: string) {
  if (LIVE) return live.rejectPurchaseRequest(id, expectedVersion, reason);
  return command("purchase.write", "Reject purchase request", (d) => {
    const row = find(d.purchaseRequests.find((r) => r.id === id), "Request");
    if (row.version !== expectedVersion) throw new DomainError("The record changed after you opened it. Review the latest version and try again.");
    if (row.status !== "Open") throw new DomainError("Only an open request can be rejected.");
    if (!reason.trim()) throw new DomainError("A reason for rejection is required.");
    Object.assign(row, { status: "Rejected", decisionNote: reason.trim(), version: row.version + 1 });
    return id;
  }, id);
}

export function saveWorkCenter(input: WorkCenter, isNew: boolean) {
  if (LIVE) return live.saveWorkCenter(input, isNew);
  return command("production.write", "Save work center", (d) => {
    if (!(input.hoursPerDay > 0 && input.hoursPerDay <= 24)) throw new DomainError("A work center runs more than 0 and at most 24 hours a day.");
    if (isNew && d.workCenters.some((w) => w.id === input.id)) throw new DomainError("This work center code is already in use.");
    if (isNew) d.workCenters.push(input);
    else Object.assign(find(d.workCenters.find((w) => w.id === input.id), "Work center"), input);
    return input.id;
  }, input.id);
}

export function recordInspection(productionOrderId: string, result: "Passed" | "Failed", note: string) {
  if (LIVE) return live.recordInspection(productionOrderId, result, note);
  return command("production.write", "Quality inspection", (d) => {
    const order = find(d.productionOrders.find((o) => o.id === productionOrderId), "Production order");
    if (order.status !== "Completed") throw new DomainError("Only a completed batch can be inspected.");
    if (result === "Failed" && !note.trim()) throw new DomainError("A failed inspection needs a note.");
    const id = next(d, "KK");
    d.inspections.unshift({ id, productionOrderId, result, note: note.trim(), date: today(), by: actor.name });
    return id;
  }, productionOrderId);
}

export function saveBudget(account: string, period: string, amount: number) {
  if (LIVE) return live.saveBudget(account, period, amount);
  return command("finance.write", "Save budget", (d) => {
    if (!/^\d{4}-(0[1-9]|1[0-2])$/.test(period)) throw new DomainError("Use a month as yyyy-MM.");
    if (!(amount >= 0)) throw new DomainError("The budget cannot be negative.");
    const row = d.budgets.find((b) => b.account === account && b.period === period);
    if (row) row.amount = round2(amount);
    else d.budgets.push({ account, period, amount: round2(amount) });
    return `${account} ${period}`;
  });
}

const ATTACHMENT_PERMISSION = (d: Db, targetType: Attachment["targetType"], targetId: string): Permission =>
  targetType === "Invoice" ? "finance.write" : targetType === "Employee" ? "hr.write" : d.orders.find((o) => o.id === targetId)?.kind === "purchase" ? "purchase.write" : "sales.write";

export function addAttachment(targetType: Attachment["targetType"], targetId: string, file: { name: string; size: number; dataUrl: string }) {
  return command(ATTACHMENT_PERMISSION(db, targetType, targetId), "Attach file", (d) => {
    if (file.size <= 0 || file.size > 2 * 1024 * 1024) throw new DomainError("Files must be between 1 byte and 2 MB.");
    const id = next(d, "EK");
    d.attachments.push({ id, targetType, targetId, fileName: file.name, size: file.size, date: today(), dataUrl: file.dataUrl });
    return id;
  }, targetId);
}

export function removeAttachment(id: string) {
  const row = db.attachments.find((a) => a.id === id);
  return command(row ? ATTACHMENT_PERMISSION(db, row.targetType, row.targetId) : null, "Remove file", (d) => {
    find(d.attachments.find((a) => a.id === id), "File");
    d.attachments = d.attachments.filter((a) => a.id !== id);
    return id;
  }, id);
}

/* Finance */

export function postInvoice(orderId: string) {
  if (LIVE) return live.postInvoice(getOrder(db, orderId));
  return command("finance.write", "Issue invoice", (d) => {
    const order = getOrder(d, orderId);
    const billable = order.lines.filter((l) => l.fulfilled > l.invoiced);
    if (billable.length === 0) throw new DomainError("There is no delivered or received quantity to invoice.");
    const partner = find(d.partners.find((p) => p.id === order.partnerId), "Partner");
    const id = next(d, order.kind === "sales" ? "FAT" : "ALF");
    const lines = billable.map((l) => ({
      productId: l.productId,
      description: d.products.find((p) => p.id === l.productId)?.name ?? l.productId,
      qty: round4(l.fulfilled - l.invoiced),
      price: l.price,
      vat: l.vat,
    }));
    const total = linesTotal(lines);
    const journalId = postJournal(
      d,
      `Invoice · ${partner.name}`,
      id,
      order.kind === "sales"
        ? [
            { account: "120", debit: total.gross, credit: 0 },
            { account: "600", debit: 0, credit: total.net },
            { account: "391", debit: 0, credit: total.vat },
          ]
        : [
            { account: "329", debit: total.net, credit: 0 },
            { account: "191", debit: total.vat, credit: 0 },
            { account: "320", debit: 0, credit: total.gross },
          ],
    );
    billable.forEach((l) => {
      l.invoiced = l.fulfilled;
    });
    const due = new Date(`${today()}T12:00:00`);
    due.setDate(due.getDate() + partner.termDays);
    d.invoices.unshift({
      id,
      kind: order.kind,
      partnerId: order.partnerId,
      orderId,
      date: today(),
      dueDate: due.toLocaleDateString("sv-SE"),
      lines,
      journalId,
    });
    return id;
  }, orderId);
}

function applyAllocations(d: Db, paymentId: string, allocations: { invoiceId: string; amount: number }[]) {
  const payment = find(d.payments.find((p) => p.id === paymentId), "Payment");
  for (const allocation of allocations.filter((a) => a.amount > 0)) {
    const invoice = find(d.invoices.find((i) => i.id === allocation.invoiceId), "Invoice");
    if (invoice.partnerId !== payment.partnerId) throw new DomainError("The invoice does not belong to this partner.");
    if (allocation.amount > invoiceOpen(d, invoice)) {
      throw new DomainError(`Allocation exceeds the outstanding amount of ${invoice.id}.`);
    }
    if (allocation.amount > paymentUnallocated(payment)) throw new DomainError("Allocation exceeds the unallocated amount of the payment.");
    payment.allocations.push({ invoiceId: invoice.id, amount: round2(allocation.amount) });
  }
}

/** Product of an invoice line; older lines only carry the product name. */
export const invoiceLineProduct = (d: Db, line: Db["invoices"][number]["lines"][number]) =>
  line.productId ?? d.products.find((p) => p.name === line.description)?.id ?? "";

export function issueCreditNote(invoiceId: string, quantities: Record<string, number>, reason: string, returnWarehouseId?: string) {
  if (LIVE) return live.issueCreditNote(invoiceId, quantities, reason, returnWarehouseId);
  return command("finance.write", "Issue credit note", (d) => {
    const invoice = find(d.invoices.find((i) => i.id === invoiceId), "Invoice");
    if (invoice.kind !== "sales") throw new DomainError("Credit notes are issued against sales invoices.");
    if (!reason.trim()) throw new DomainError("A reason is required.");
    const order = d.orders.find((o) => o.id === invoice.orderId);
    const lines = invoice.lines
      .map((l) => ({ productId: invoiceLineProduct(d, l), qty: quantities[invoiceLineProduct(d, l)] ?? 0, price: l.price, vat: l.vat, invoiced: l.qty }))
      .filter((l) => l.qty > 0);
    if (lines.length === 0) throw new DomainError("Enter a quantity on at least one line.");
    for (const line of lines) {
      const credited = d.creditNotes.filter((c) => c.invoiceId === invoiceId).flatMap((c) => c.lines).filter((x) => x.productId === line.productId).reduce((s, x) => s + x.qty, 0);
      if (line.qty > line.invoiced - credited) throw new DomainError("The credit exceeds the invoiced quantity not yet credited.");
    }
    const total = linesTotal(lines);
    if (total.gross > invoiceOpen(d, invoice)) throw new DomainError("The credit note exceeds the unpaid invoice balance; refunds of paid amounts are not supported.");
    const id = next(d, "ALC");
    const journal: JournalLine[] = [
      { account: "600", debit: total.net, credit: 0 },
      { account: "391", debit: total.vat, credit: 0 },
      { account: "120", debit: 0, credit: total.gross },
    ];
    if (returnWarehouseId) {
      for (const line of lines) {
        const issued = order?.fulfilments.flatMap((f) => f.lines).find((x) => x.productId === line.productId);
        const unitCost = issued?.unitCost ?? 0;
        stockIn(d, "In", line.productId, returnWarehouseId, line.qty, unitCost, id);
        const value = round2(line.qty * unitCost);
        if (value > 0) journal.push({ account: stockAccount(d, line.productId), debit: value, credit: 0 }, { account: "621", debit: 0, credit: value });
      }
    }
    postJournal(d, `Credit note · ${invoice.id}`, id, journal);
    d.creditNotes.unshift({ id, invoiceId, partnerId: invoice.partnerId, date: today(), reason: reason.trim(), lines: lines.map(({ invoiced: _, ...l }) => l), total: total.gross, warehouseId: returnWarehouseId });
    return id;
  }, invoiceId);
}

export function recordPayment(input: {
  kind: "Collection" | "Payment";
  partnerId: string;
  amount: number;
  method: "Bank" | "Cash";
  allocations: { invoiceId: string; amount: number }[];
}) {
  if (LIVE) return live.recordPayment(input);
  return command("finance.write", input.kind, (d) => {
    positive(input.amount, "Amount");
    const id = next(d, input.kind === "Collection" ? "TAH" : "ODE");
    d.payments.unshift({ ...input, id, amount: round2(input.amount), date: today(), allocations: [] });
    applyAllocations(d, id, input.allocations);
    const cash = input.method === "Bank" ? "102" : "100";
    postJournal(
      d,
      `${input.kind} · ${d.partners.find((p) => p.id === input.partnerId)?.name}`,
      id,
      input.kind === "Collection"
        ? [{ account: cash, debit: input.amount, credit: 0 }, { account: "120", debit: 0, credit: input.amount }]
        : [{ account: "320", debit: input.amount, credit: 0 }, { account: cash, debit: 0, credit: input.amount }],
    );
    return id;
  });
}

export function allocatePayment(paymentId: string, allocations: { invoiceId: string; amount: number }[]) {
  if (LIVE) throw new DomainError("The ERP API allocates payments when they are recorded; allocations cannot be added to an existing payment later.");
  return command("finance.write", "Allocate payment", (d) => {
    applyAllocations(d, paymentId, allocations);
    return paymentId;
  }, paymentId);
}

export function postManualJournal(description: string, lines: JournalLine[]) {
  if (LIVE) return live.postManualJournal(description, lines);
  return command("finance.write", "Journal entry", (d) => postJournal(d, description, "Manual", lines));
}

export function reverseJournal(id: string) {
  if (LIVE) return live.reverseJournal(id);
  return command("finance.write", "Reversal", (d) => {
    const journal = find(d.journals.find((j) => j.id === id), "Journal entry");
    if (journal.reversedBy) throw new DomainError("This entry has already been reversed.");
    if (journal.reversalOf) throw new DomainError("A reversal cannot itself be reversed.");
    if (journal.source !== "Manual") throw new DomainError("An entry linked to a source document cannot be reversed here.");
    journal.reversedBy = postJournal(
      d,
      `Reversal · ${journal.description}`,
      "Manual",
      journal.lines.map((l) => ({ account: l.account, debit: l.credit, credit: l.debit })),
      journal.id,
    );
    return journal.reversedBy;
  }, id);
}

/* Production */

export function saveBom(productId: string, outputQty: number, components: Bom["components"]) {
  if (LIVE) return live.saveBom(productId, outputQty, components, db.boms);
  return command("production.write", "Save recipe", (d) => {
    positive(outputQty, "Output quantity");
    if (components.length === 0) throw new DomainError("Add at least one component.");
    components.forEach((c) => positive(c.qty, "Component quantity"));
    if (components.some((c) => c.productId === productId)) throw new DomainError("A product cannot be its own component.");
    const current = d.boms.find((b) => b.productId === productId && b.active);
    if (current) current.active = false;
    const version = (current?.version ?? 0) + 1;
    const id = `REC-${productId.split("-")[1]}-V${version}`;
    d.boms.push({ id, productId, version, outputQty, active: true, components });
    return id;
  }, productId);
}

export function createProductionOrder(bomId: string, quantity: number, warehouseId: string, plan: ProductionPlan = {}) {
  if (LIVE) return live.createProductionOrder(bomId, quantity, warehouseId, plan);
  if ((plan.plannedHours ?? 0) < 0) throw new DomainError("Planned hours cannot be negative.");
  return command("production.write", "Create production order", (d) => {
    positive(quantity, "Quantity");
    const bom = find(d.boms.find((b) => b.id === bomId && b.active), "Active recipe");
    const id = next(d, "URT");
    d.productionOrders.unshift({ id, bomId, productId: bom.productId, qty: quantity, warehouseId, date: today(), status: "Planned", ...plan });
    return id;
  });
}

export function completeProduction(id: string, good: number, rejected: number, actuals: Record<string, number>, rejectReason?: string) {
  if (LIVE) return live.completeProduction(id, good, rejected, actuals, rejectReason);
  return command("production.write", "Complete production", (d) => {
    const order = find(d.productionOrders.find((o) => o.id === id), "Production order");
    if (order.status === "Completed") throw new DomainError("This order is already completed.");
    positive(good, "Good output");
    if (rejected < 0 || round4(good + rejected) !== order.qty) {
      throw new DomainError(`Good output plus scrap must equal the order quantity (${order.qty}).`);
    }
    const bom = find(d.boms.find((b) => b.id === order.bomId), "Recipe");
    let materialCost = 0;
    const consumption = bom.components.map((component) => {
      const actual = actuals[component.productId];
      positive(actual, "Actual consumption");
      const unitCost = stockOut(d, "Out", component.productId, order.warehouseId, actual, id);
      materialCost += actual * unitCost;
      return { productId: component.productId, planned: round4((component.qty / bom.outputQty) * order.qty), actual, unitCost };
    });
    materialCost = round2(materialCost);
    const unitCost = round4(materialCost / good);
    stockIn(d, "In", order.productId, order.warehouseId, good, unitCost, id);
    postJournal(d, `Production completion · ${id}`, id, [
      { account: "152", debit: materialCost, credit: 0 },
      { account: "150", debit: 0, credit: materialCost },
    ]);
    order.status = "Completed";
    order.result = { date: today(), good, rejected, materialCost, unitCost, consumption, rejectReason: rejected > 0 ? rejectReason?.trim() || undefined : undefined };
    return id;
  }, id);
}

/* HR */

export function saveEmployee(input: Omit<Employee, "id"> & { id?: string }) {
  if (LIVE) return live.saveEmployee(input, db.employees);
  return command("hr.write", "Save employee", (d) => {
    if (input.id) {
      Object.assign(find(d.employees.find((e) => e.id === input.id), "Employee"), input);
      return input.id;
    }
    d.seq.PER = Math.max(d.seq.PER ?? 0, d.employees.length);
    const id = next(d, "PER", 3);
    d.employees.push({ ...input, id });
    return id;
  });
}

/** The employee ID comes from the signed-in actor, never from client input. */
export function requestOwnLeave(input: { type: "Annual" | "Personal" | "Sick"; start: string; end: string; note: string }) {
  if (LIVE) return live.requestOwnLeave(input);
  return command(null, "Leave request", (d) => {
    const employee = find(d.employees.find((e) => e.id === actor.employeeId), "Employee");
    if (input.end < input.start) throw new DomainError("The end date cannot be before the start date.");
    const days = workdays(input.start, input.end);
    if (days === 0) throw new DomainError("There are no working days in the selected range.");
    const overlap = d.leaves.some(
      (l) => l.employeeId === employee.id && l.status !== "Rejected" && l.start <= input.end && l.end >= input.start,
    );
    if (overlap) throw new DomainError("You already have leave that overlaps these dates.");
    if (input.type === "Annual") {
      const balance = leaveBalance(d, employee);
      if (days > balance.remaining - balance.pending) {
        throw new DomainError(`Insufficient leave balance: ${balance.remaining - balance.pending} days available.`);
      }
    }
    const id = next(d, "IZN");
    d.leaves.unshift({ ...input, id, employeeId: employee.id, days, status: "Pending" });
    return id;
  });
}

export function decideLeave(id: string, decision: "Approved" | "Rejected", note: string) {
  if (LIVE) return live.decideLeave(id, decision, note);
  return command("leave.decide", `Leave decision: ${decision}`, (d) => {
    const leave = find(d.leaves.find((l) => l.id === id), "Leave request");
    if (leave.status !== "Pending") throw new DomainError("This request has already been decided.");
    if (leave.employeeId === actor.employeeId) throw new DomainError("You cannot decide on your own leave request.");
    if (decision === "Rejected" && !note.trim()) throw new DomainError("A reason for rejection is required.");
    if (decision === "Approved" && leave.type === "Annual") {
      const employee = find(d.employees.find((e) => e.id === leave.employeeId), "Employee");
      if (leave.days > leaveBalance(d, employee).remaining) throw new DomainError("The employee does not have enough leave balance.");
    }
    leave.status = decision;
    leave.decidedBy = actor.name;
    leave.decisionNote = note;
    return id;
  }, id);
}

export function addTimeEntry(employeeId: string, entryDate: string, hours: number, overtime: number) {
  if (LIVE) return live.addTimeEntry(employeeId, entryDate, hours, overtime);
  return command("hr.write", "Time entry", (d) => {
    positive(hours, "Hours worked");
    if (hours > 12 || overtime < 0 || overtime > 6) throw new DomainError("Hour values are out of the valid range.");
    if (d.timeEntries.some((t) => t.employeeId === employeeId && t.date === entryDate)) {
      throw new DomainError("An entry already exists for this date.");
    }
    const id = next(d, "MES");
    d.timeEntries.unshift({ id, employeeId, date: entryDate, hours, overtime });
    return id;
  }, employeeId);
}

/* Energy */

export function recordElectricity(input: { period: string; source: string; meterStart: number | null; meterEnd: number | null; estimate: number | null }) {
  if (LIVE) return live.recordElectricity(input);
  return command("energy.write", "Electricity record", (d) => {
    const id = next(d, "ENJ", 3);
    const base = { id, period: input.period, source: input.source, kind: "Electricity" as const, unit: "kWh" as const };
    if (input.meterStart !== null && input.meterEnd !== null) {
      if (input.meterEnd < input.meterStart) throw new DomainError("The end meter reading cannot be lower than the start reading.");
      const qty = round4(input.meterEnd - input.meterStart);
      d.observations.unshift({ ...base, status: "Measured", qty, basis: `Meter difference: ${input.meterEnd} − ${input.meterStart}` });
    } else if (input.estimate !== null) {
      positive(input.estimate, "Estimated consumption");
      d.observations.unshift({ ...base, status: "Estimated", qty: input.estimate, basis: "User estimate" });
    } else {
      d.observations.unshift({ ...base, status: "Unknown", qty: null, basis: "No data entered" });
    }
    return id;
  });
}

export function recordTransport(input: { date: string; vehicle: string; route: string; km: number; litersPer100: number }) {
  if (LIVE) return live.recordTransport(input);
  return command("energy.write", "Transport record", (d) => {
    positive(input.km, "Distance");
    positive(input.litersPer100, "Fuel consumption");
    const observationId = next(d, "ENJ", 3);
    d.observations.unshift({
      id: observationId,
      period: input.date.slice(0, 7),
      source: `${input.vehicle} fuel`,
      kind: "Fuel",
      unit: "L",
      status: "Estimated",
      qty: round4((input.km * input.litersPer100) / 100),
      basis: `${input.km} km × ${input.litersPer100} L/100 km`,
    });
    d.transportLegs.unshift({ ...input, id: next(d, "NAK", 3), observationId });
    return observationId;
  });
}

export function allocateEnergy(observationId: string, targetType: "Production" | "Warehouse" | "Shipment", target: string, qty: number) {
  if (LIVE) return live.allocateEnergy();
  return command("energy.write", "Allocate energy", (d) => {
    positive(qty, "Allocation quantity");
    const observation = find(d.observations.find((o) => o.id === observationId), "Energy record");
    if (observation.replacedBy) throw new DomainError("An estimate that has been replaced cannot be allocated.");
    if (observation.qty === null) throw new DomainError("A record with unknown quantity cannot be allocated.");
    if (round4(allocatedQty(d, observationId) + qty) > observation.qty) {
      throw new DomainError("Allocation exceeds the source quantity.");
    }
    const id = next(d, "DAG", 3);
    d.allocations.push({ id, observationId, targetType, target, qty });
    return id;
  }, observationId);
}

export function replaceEstimate(observationId: string, measured: number) {
  if (LIVE) return live.replaceEstimate(observationId, measured);
  return command("energy.write", "Replace estimate with measurement", (d) => {
    positive(measured, "Measured quantity");
    const old = find(d.observations.find((o) => o.id === observationId), "Energy record");
    if (old.status === "Measured" || old.replacedBy) throw new DomainError("Only an active estimate or unknown record can be replaced.");
    const id = next(d, "ENJ", 3);
    old.replacedBy = id;
    d.observations.unshift({ ...old, id, status: "Measured", qty: measured, basis: `Measurement replacing ${old.id}`, replaces: old.id, replacedBy: undefined });
    d.allocations.filter((a) => a.observationId === old.id).forEach((a) => {
      a.observationId = id;
    });
    if (allocatedQty(d, id) > measured) throw new DomainError("Existing allocations exceed the measured quantity.");
    return id;
  }, observationId);
}

/* Synthetic history: it runs through the real commands, so stock and accounting start consistent. */

function as(role: Role, day: string, fn: () => void) {
  actor = PERSONAS[role];
  clock = day;
  fn();
}

function bootstrap() {
  db.seq = { ENJ: 4, DAG: 2, NAK: 1 };
  const vat = 20;
  as("warehouse", "2026-09-30", () => {
    const opening: [string, string, number, number][] = [
      ["HM-100", "DEP-URT", 220, 850],
      ["HM-110", "DEP-URT", 900, 120],
      ["HM-120", "DEP-URT", 300, 45],
      ["HM-130", "DEP-URT", 100, 160],
      ["HM-140", "DEP-URT", 60, 210],
      ["MM-200", "DEP-MRK", 40, 1900],
      ["MM-210", "DEP-MRK", 70, 1400],
      ["TC-300", "DEP-MRK", 90, 320],
      ["MM-200", "DEP-IZM", 15, 1900],
      ["MM-210", "DEP-IZM", 20, 1400],
      ["TC-300", "DEP-IZM", 10, 320],
    ];
    opening.forEach(([productId, warehouseId, qty, unitCost]) =>
      applyMovement({ type: "In", productId, warehouseId, qty, unitCost, reason: "Opening stock" }),
    );
  });

  as("purchasing", "2026-10-01", () => {
    createOrder({ kind: "purchase", partnerId: "TED-001", warehouseId: "DEP-URT", note: "October tabletop purchase", lines: [{ productId: "HM-100", qty: 100, price: 860, vat }] });
    submitPurchase("SAS-0001", 1);
    createOrder({ kind: "purchase", partnerId: "TED-002", warehouseId: "DEP-URT", note: "Leg stock top-up", lines: [{ productId: "HM-110", qty: 400, price: 125, vat }] });
    submitPurchase("SAS-0002", 1);
  });
  as("manager", "2026-10-02", () => {
    decidePurchase("SAS-0001", "Approved", "Within budget.", 2);
    decidePurchase("SAS-0002", "Approved", "", 2);
  });
  as("warehouse", "2026-10-05", () => {
    fulfilOrder("SAS-0001", { "HM-100": 100 });
    fulfilOrder("SAS-0002", { "HM-110": 250 });
  });
  as("finance", "2026-10-06", () => postInvoice("SAS-0001"));
  as("finance", "2026-10-16", () =>
    recordPayment({ kind: "Payment", partnerId: "TED-001", amount: 60000, method: "Bank", allocations: [{ invoiceId: "ALF-0001", amount: 60000 }] }),
  );

  as("sales", "2026-10-07", () => {
    createOrder({ kind: "sales", partnerId: "MUS-001", warehouseId: "DEP-MRK", note: "", lines: [{ productId: "MM-200", qty: 12, price: 4850, vat }, { productId: "TC-300", qty: 10, price: 690, vat }] });
    createOrder({ kind: "sales", partnerId: "MUS-003", warehouseId: "DEP-MRK", note: "Showroom refresh", lines: [{ productId: "MM-210", qty: 30, price: 2950, vat }] });
  });
  as("warehouse", "2026-10-09", () => {
    fulfilOrder("SAT-0001", { "MM-200": 12, "TC-300": 10 });
    fulfilOrder("SAT-0002", { "MM-210": 20 });
  });
  as("finance", "2026-10-12", () => {
    postInvoice("SAT-0001");
    postInvoice("SAT-0002");
    postManualJournal("October office rent", [{ account: "770", debit: 42000, credit: 0 }, { account: "102", debit: 0, credit: 42000 }]);
  });
  as("finance", "2026-10-28", () =>
    recordPayment({ kind: "Collection", partnerId: "MUS-001", amount: 78120, method: "Bank", allocations: [{ invoiceId: "FAT-0001", amount: 78120 }] }),
  );

  as("production", "2026-10-14", () => createProductionOrder("REC-200", 100, "DEP-URT"));
  as("production", "2026-10-20", () =>
    completeProduction("URT-0001", 98, 2, { "HM-100": 101, "HM-110": 404, "HM-120": 100 }),
  );

  as("purchasing", "2026-11-10", () => {
    createOrder({ kind: "purchase", partnerId: "TED-003", warehouseId: "DEP-URT", note: "For chair production", lines: [{ productId: "HM-130", qty: 200, price: 165, vat }, { productId: "HM-140", qty: 80, price: 215, vat }] });
    submitPurchase("SAS-0003", 1);
    createOrder({ kind: "purchase", partnerId: "TED-002", warehouseId: "DEP-URT", note: "", lines: [{ productId: "HM-120", qty: 200, price: 47, vat }] });
  });
  as("sales", "2026-11-12", () =>
    createOrder({ kind: "sales", partnerId: "MUS-002", warehouseId: "DEP-MRK", note: "New office floor", lines: [{ productId: "MM-200", qty: 20, price: 4700, vat }] }),
  );
  as("production", "2026-11-13", () => {
    createProductionOrder("REC-200", 40, "DEP-URT");
    createProductionOrder("REC-210", 120, "DEP-URT");
  });

  as("sales", "2026-10-01", () => requestOwnLeave({ type: "Annual", start: "2026-10-13", end: "2026-10-15", note: "Family visit" }));
  as("hr", "2026-10-02", () => decideLeave("IZN-0001", "Approved", ""));
  as("production", "2026-11-02", () => requestOwnLeave({ type: "Annual", start: "2026-11-09", end: "2026-11-11", note: "" }));
  as("hr", "2026-11-03", () => decideLeave("IZN-0002", "Rejected", "Peak production period."));
  as("employee", "2026-11-16", () => requestOwnLeave({ type: "Annual", start: "2026-11-23", end: "2026-11-25", note: "Personal matters" }));
  as("warehouse", "2026-11-17", () => requestOwnLeave({ type: "Personal", start: "2026-11-27", end: "2026-11-27", note: "Official appointment" }));

  as("hr", "2026-11-14", () => {
    db.employees.filter((e) => e.id !== "PER-004").forEach((employee, index) => {
      for (const month of ["2026-10", "2026-11"]) {
        const days = month === "2026-10" ? 31 : 13;
        for (let day = 1; day <= days; day += 1) {
          const entryDate = `${month}-${String(day).padStart(2, "0")}`;
          if (workdays(entryDate, entryDate) === 1) {
            db.seq.MES = (db.seq.MES ?? 0) + 1;
            db.timeEntries.push({
              id: `MES-${String(db.seq.MES).padStart(4, "0")}`,
              employeeId: employee.id,
              date: entryDate,
              hours: 8,
              overtime: (day + index) % 7 === 0 ? 2 : 0,
            });
          }
        }
      }
    });
  });

  clock = null;
  actor = PERSONAS.admin;
}

if (!LIVE) bootstrap();
