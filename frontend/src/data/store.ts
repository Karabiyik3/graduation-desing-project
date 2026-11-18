import { useSyncExternalStore } from "react";
import { round2, round4 } from "@/lib/format";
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
} from "@/data/types";

/**
 * Yalnızca tarayıcı belleğinde çalışan demo veri katmanı. Kurallar arayüzün davranışını
 * göstermek içindir; gerçek yetki, transaction ve idempotency denetimi backend'e aittir.
 */
export class DomainError extends Error {}

let db: Db = createBaseDb();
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
export const today = () => clock ?? new Date().toLocaleDateString("sv-SE");
const nowIso = () => (clock ? `${clock}T09:30:00` : new Date().toISOString());

function next(d: Db, prefix: string, pad = 4) {
  d.seq[prefix] = (d.seq[prefix] ?? 0) + 1;
  return `${prefix}-${String(d.seq[prefix]).padStart(pad, "0")}`;
}

function auditEntry(action: string, reference: string, outcome: "Başarılı" | "Reddedildi", detail: string) {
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

/** Taslak üzerinde çalışır; hata olursa taslak atılır ve hiçbir parça kesinleşmez. */
function command(permission: Permission | null, action: string, fn: (d: Db) => string, reference = "—") {
  try {
    if (permission && !can(actor.role, permission)) {
      throw new DomainError("Bu işlem için yetkiniz yok.");
    }
    const draft = structuredClone(db);
    const ref = fn(draft);
    draft.audit.unshift(auditEntry(action, ref, "Başarılı", ""));
    db = draft;
    notify();
    return ref;
  } catch (error) {
    if (error instanceof DomainError) {
      db = { ...db, audit: [auditEntry(action, reference, "Reddedildi", error.message), ...db.audit] };
      notify();
    }
    throw error;
  }
}

function find<T>(value: T | undefined, label: string): T {
  if (value === undefined) throw new DomainError(`${label} bulunamadı.`);
  return value;
}

function positive(value: number, label: string) {
  if (!Number.isFinite(value) || value <= 0) throw new DomainError(`${label} sıfırdan büyük olmalı.`);
}

function stockAccount(d: Db, productId: string) {
  const type = find(d.products.find((p) => p.id === productId), "Ürün").type;
  return type === "Hammadde" ? "150" : type === "Mamul" ? "152" : "153";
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
    throw new DomainError(`${name} için stok yetersiz: mevcut ${balance.qty}, istenen ${qty}.`);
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
  if (lines.length < 2) throw new DomainError("Fişte en az iki satır olmalı.");
  if (debit !== credit) throw new DomainError(`Fiş dengesiz: borç ${debit}, alacak ${credit}.`);
  const id = next(d, "YEV");
  d.journals.unshift({ id, date: today(), description, source, lines, reversalOf });
  return id;
}

/* Tanımlar */

export function saveProduct(input: Product, isNew: boolean) {
  return command("catalog.write", "Ürün kaydet", (d) => {
    if (isNew && d.products.some((p) => p.id === input.id)) throw new DomainError("Bu ürün kodu kullanılıyor.");
    if (isNew) d.products.push(input);
    else Object.assign(find(d.products.find((p) => p.id === input.id), "Ürün"), input);
    return input.id;
  }, input.id);
}

export function saveWarehouse(input: Warehouse, isNew: boolean) {
  return command("catalog.write", "Depo kaydet", (d) => {
    if (isNew && d.warehouses.some((w) => w.id === input.id)) throw new DomainError("Bu depo kodu kullanılıyor.");
    if (!input.active && d.balances.some((b) => b.warehouseId === input.id && b.qty > 0)) {
      throw new DomainError("Stoğu bulunan depo pasifleştirilemez.");
    }
    if (isNew) d.warehouses.push(input);
    else Object.assign(find(d.warehouses.find((w) => w.id === input.id), "Depo"), input);
    return input.id;
  }, input.id);
}

export function savePartner(input: Omit<Partner, "id"> & { id?: string }) {
  return command("partners.write", "İş ortağı kaydet", (d) => {
    if (input.id) {
      Object.assign(find(d.partners.find((p) => p.id === input.id), "İş ortağı"), input);
      return input.id;
    }
    const prefix = input.kind === "Müşteri" ? "MUS" : "TED";
    const count = d.partners.filter((p) => p.kind === input.kind).length;
    d.seq[prefix] = Math.max(d.seq[prefix] ?? 0, count);
    const id = next(d, prefix, 3);
    d.partners.push({ ...input, id });
    return id;
  });
}

export function updateUser(id: string, patch: { role?: Role; active?: boolean }) {
  return command("users.manage", "Kullanıcı güncelle", (d) => {
    const user = find(d.users.find((u) => u.id === id), "Kullanıcı");
    if (user.email === actor.email) throw new DomainError("Kendi rolünüzü veya durumunuzu değiştiremezsiniz.");
    Object.assign(user, patch);
    return id;
  }, id);
}

/* Stok */

export function applyMovement(input: {
  type: "Giriş" | "Çıkış" | "Transfer";
  productId: string;
  warehouseId: string;
  toWarehouseId?: string;
  qty: number;
  unitCost?: number;
  reason: string;
}) {
  return command("stock.move", `Stok ${input.type.toLowerCase()}`, (d) => {
    positive(input.qty, "Miktar");
    const account = stockAccount(d, input.productId);
    const source = input.reason || "Manuel hareket";
    if (input.type === "Giriş") {
      const cost = input.unitCost ?? 0;
      positive(cost, "Birim maliyet");
      stockIn(d, "Giriş", input.productId, input.warehouseId, input.qty, cost, source);
      postJournal(d, `Stok girişi · ${source}`, source, [
        { account, debit: input.qty * cost, credit: 0 },
        { account: "500", debit: 0, credit: input.qty * cost },
      ]);
    } else if (input.type === "Çıkış") {
      const cost = stockOut(d, "Çıkış", input.productId, input.warehouseId, input.qty, source);
      postJournal(d, `Stok çıkışı · ${source}`, source, [
        { account: "770", debit: input.qty * cost, credit: 0 },
        { account, debit: 0, credit: input.qty * cost },
      ]);
    } else {
      if (!input.toWarehouseId || input.toWarehouseId === input.warehouseId) {
        throw new DomainError("Transfer için farklı bir hedef depo seçin.");
      }
      const cost = stockOut(d, "Transfer Çıkış", input.productId, input.warehouseId, input.qty, source);
      stockIn(d, "Transfer Giriş", input.productId, input.toWarehouseId, input.qty, cost, source);
    }
    return d.movements[0].id;
  }, input.productId);
}

/* Sipariş ve karşılama */

export function createOrder(input: {
  kind: OrderKind;
  partnerId: string;
  warehouseId: string;
  note: string;
  lines: { productId: string; qty: number; price: number; vat: number }[];
}) {
  return command(input.kind === "sales" ? "sales.write" : "purchase.write", input.kind === "sales" ? "Satış siparişi oluştur" : "Satın alma taslağı oluştur", (d) => {
    if (input.lines.length === 0) throw new DomainError("En az bir satır ekleyin.");
    if (new Set(input.lines.map((l) => l.productId)).size !== input.lines.length) {
      throw new DomainError("Aynı ürün birden fazla satırda olamaz.");
    }
    for (const line of input.lines) {
      positive(line.qty, "Miktar");
      positive(line.price, "Birim fiyat");
      if (!find(d.products.find((p) => p.id === line.productId), "Ürün").active) {
        throw new DomainError("Pasif ürün siparişe eklenemez.");
      }
    }
    const id = next(d, input.kind === "sales" ? "SAT" : "SAS");
    d.orders.unshift({
      ...input,
      id,
      date: today(),
      status: input.kind === "sales" ? "Onaylandı" : "Taslak",
      version: 1,
      createdBy: actor.name,
      lines: input.lines.map((l) => ({ ...l, fulfilled: 0, invoiced: 0 })),
      decisions: [],
      fulfilments: [],
    });
    return id;
  });
}

function getOrder(d: Db, id: string) {
  return find(d.orders.find((o) => o.id === id), "Sipariş");
}

function assertVersion(order: Order, expected: number) {
  if (order.version !== expected) {
    throw new DomainError("Kayıt siz açtıktan sonra değişti. Güncel hâlini inceleyip tekrar deneyin.");
  }
}

export function submitPurchase(id: string, expectedVersion: number) {
  return command("purchase.write", "Satın almayı onaya gönder", (d) => {
    const order = getOrder(d, id);
    assertVersion(order, expectedVersion);
    if (order.status !== "Taslak") throw new DomainError("Yalnızca taslak gönderilebilir.");
    order.status = "Onay Bekliyor";
    order.version += 1;
    return id;
  }, id);
}

export function decidePurchase(id: string, decision: "Onaylandı" | "Reddedildi", note: string, expectedVersion: number) {
  return command("purchase.decide", `Satın alma kararı: ${decision}`, (d) => {
    const order = getOrder(d, id);
    assertVersion(order, expectedVersion);
    if (order.status !== "Onay Bekliyor") throw new DomainError("Bu sipariş karar beklemiyor.");
    if (decision === "Reddedildi" && !note.trim()) throw new DomainError("Ret gerekçesi zorunlu.");
    order.status = decision;
    order.version += 1;
    order.decisions.push({ at: nowIso(), by: actor.name, decision, note });
    return id;
  }, id);
}

export function fulfilOrder(id: string, quantities: Record<string, number>) {
  return command(null, "Teslimat veya mal kabul", (d) => {
    const order = getOrder(d, id);
    if (!can(actor.role, order.kind === "sales" ? "sales.deliver" : "purchase.receive")) {
      throw new DomainError("Bu işlem için yetkiniz yok.");
    }
    if (order.status !== "Onaylandı" && order.status !== "Kısmi") {
      throw new DomainError("Sipariş bu işlem için uygun durumda değil.");
    }
    const entries = order.lines.filter((l) => (quantities[l.productId] ?? 0) > 0);
    if (entries.length === 0) throw new DomainError("En az bir satıra miktar girin.");

    const docId = next(d, order.kind === "sales" ? "TES" : "KAB");
    const lines = [];
    const journal: JournalLine[] = [];
    for (const line of entries) {
      const amount = quantities[line.productId];
      if (line.fulfilled + amount > line.qty) {
        throw new DomainError(`${line.productId}: kalan ${line.qty - line.fulfilled} miktarından fazlası işlenemez.`);
      }
      const account = stockAccount(d, line.productId);
      let unitCost = line.price;
      if (order.kind === "sales") {
        unitCost = stockOut(d, "Çıkış", line.productId, order.warehouseId, amount, docId);
        journal.push({ account: "621", debit: amount * unitCost, credit: 0 }, { account, debit: 0, credit: amount * unitCost });
      } else {
        stockIn(d, "Giriş", line.productId, order.warehouseId, amount, unitCost, docId);
        journal.push({ account, debit: amount * unitCost, credit: 0 }, { account: "329", debit: 0, credit: amount * unitCost });
      }
      line.fulfilled = round4(line.fulfilled + amount);
      lines.push({ productId: line.productId, qty: amount, unitCost });
    }
    postJournal(d, `${order.kind === "sales" ? "Teslimat" : "Mal kabul"} · ${order.id}`, docId, journal);
    order.fulfilments.push({ id: docId, date: today(), by: actor.name, lines });
    order.status = order.lines.every((l) => l.fulfilled >= l.qty) ? "Tamamlandı" : "Kısmi";
    order.version += 1;
    return docId;
  }, id);
}

/* Finans */

export function postInvoice(orderId: string) {
  return command("finance.write", "Fatura kes", (d) => {
    const order = getOrder(d, orderId);
    const billable = order.lines.filter((l) => l.fulfilled > l.invoiced);
    if (billable.length === 0) throw new DomainError("Faturalanacak teslim veya kabul miktarı yok.");
    const partner = find(d.partners.find((p) => p.id === order.partnerId), "İş ortağı");
    const id = next(d, order.kind === "sales" ? "FAT" : "ALF");
    const lines = billable.map((l) => ({
      description: d.products.find((p) => p.id === l.productId)?.name ?? l.productId,
      qty: round4(l.fulfilled - l.invoiced),
      price: l.price,
      vat: l.vat,
    }));
    const total = linesTotal(lines);
    const journalId = postJournal(
      d,
      `Fatura · ${partner.name}`,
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
  const payment = find(d.payments.find((p) => p.id === paymentId), "Ödeme");
  for (const allocation of allocations.filter((a) => a.amount > 0)) {
    const invoice = find(d.invoices.find((i) => i.id === allocation.invoiceId), "Fatura");
    if (invoice.partnerId !== payment.partnerId) throw new DomainError("Fatura bu iş ortağına ait değil.");
    if (allocation.amount > invoiceOpen(d, invoice)) {
      throw new DomainError(`${invoice.id} için dağıtım kalan tutarı aşıyor.`);
    }
    if (allocation.amount > paymentUnallocated(payment)) throw new DomainError("Dağıtım, ödemenin kalan tutarını aşıyor.");
    payment.allocations.push({ invoiceId: invoice.id, amount: round2(allocation.amount) });
  }
}

export function recordPayment(input: {
  kind: "Tahsilat" | "Ödeme";
  partnerId: string;
  amount: number;
  method: "Banka" | "Kasa";
  allocations: { invoiceId: string; amount: number }[];
}) {
  return command("finance.write", input.kind, (d) => {
    positive(input.amount, "Tutar");
    const id = next(d, input.kind === "Tahsilat" ? "TAH" : "ODE");
    d.payments.unshift({ ...input, id, amount: round2(input.amount), date: today(), allocations: [] });
    applyAllocations(d, id, input.allocations);
    const cash = input.method === "Banka" ? "102" : "100";
    postJournal(
      d,
      `${input.kind} · ${d.partners.find((p) => p.id === input.partnerId)?.name}`,
      id,
      input.kind === "Tahsilat"
        ? [{ account: cash, debit: input.amount, credit: 0 }, { account: "120", debit: 0, credit: input.amount }]
        : [{ account: "320", debit: input.amount, credit: 0 }, { account: cash, debit: 0, credit: input.amount }],
    );
    return id;
  });
}

export function allocatePayment(paymentId: string, allocations: { invoiceId: string; amount: number }[]) {
  return command("finance.write", "Ödeme dağıt", (d) => {
    applyAllocations(d, paymentId, allocations);
    return paymentId;
  }, paymentId);
}

export function postManualJournal(description: string, lines: JournalLine[]) {
  return command("finance.write", "Muhasebe fişi", (d) => postJournal(d, description, "Manuel", lines));
}

export function reverseJournal(id: string) {
  return command("finance.write", "Ters kayıt", (d) => {
    const journal = find(d.journals.find((j) => j.id === id), "Fiş");
    if (journal.reversedBy) throw new DomainError("Bu fiş zaten ters çevrilmiş.");
    if (journal.reversalOf) throw new DomainError("Ters kayıt yeniden ters çevrilemez.");
    if (journal.source !== "Manuel") throw new DomainError("Kaynak belgeye bağlı fiş buradan ters çevrilemez.");
    journal.reversedBy = postJournal(
      d,
      `Ters kayıt · ${journal.description}`,
      "Manuel",
      journal.lines.map((l) => ({ account: l.account, debit: l.credit, credit: l.debit })),
      journal.id,
    );
    return journal.reversedBy;
  }, id);
}

/* Üretim */

export function saveBom(productId: string, outputQty: number, components: Bom["components"]) {
  return command("production.write", "Reçete kaydet", (d) => {
    positive(outputQty, "Çıktı miktarı");
    if (components.length === 0) throw new DomainError("En az bir bileşen ekleyin.");
    components.forEach((c) => positive(c.qty, "Bileşen miktarı"));
    if (components.some((c) => c.productId === productId)) throw new DomainError("Ürün kendi bileşeni olamaz.");
    const current = d.boms.find((b) => b.productId === productId && b.active);
    if (current) current.active = false;
    const version = (current?.version ?? 0) + 1;
    const id = `REC-${productId.split("-")[1]}-V${version}`;
    d.boms.push({ id, productId, version, outputQty, active: true, components });
    return id;
  }, productId);
}

export function createProductionOrder(bomId: string, quantity: number, warehouseId: string) {
  return command("production.write", "Üretim emri oluştur", (d) => {
    positive(quantity, "Miktar");
    const bom = find(d.boms.find((b) => b.id === bomId && b.active), "Aktif reçete");
    const id = next(d, "URT");
    d.productionOrders.unshift({ id, bomId, productId: bom.productId, qty: quantity, warehouseId, date: today(), status: "Planlandı" });
    return id;
  });
}

export function completeProduction(id: string, good: number, rejected: number, actuals: Record<string, number>) {
  return command("production.write", "Üretim tamamla", (d) => {
    const order = find(d.productionOrders.find((o) => o.id === id), "Üretim emri");
    if (order.status === "Tamamlandı") throw new DomainError("Bu emir zaten tamamlanmış.");
    positive(good, "Sağlam çıktı");
    if (rejected < 0 || round4(good + rejected) !== order.qty) {
      throw new DomainError(`Sağlam ve fire toplamı emir miktarına (${order.qty}) eşit olmalı.`);
    }
    const bom = find(d.boms.find((b) => b.id === order.bomId), "Reçete");
    let materialCost = 0;
    const consumption = bom.components.map((component) => {
      const actual = actuals[component.productId];
      positive(actual, "Gerçek tüketim");
      const unitCost = stockOut(d, "Çıkış", component.productId, order.warehouseId, actual, id);
      materialCost += actual * unitCost;
      return { productId: component.productId, planned: round4((component.qty / bom.outputQty) * order.qty), actual, unitCost };
    });
    materialCost = round2(materialCost);
    const unitCost = round4(materialCost / good);
    stockIn(d, "Giriş", order.productId, order.warehouseId, good, unitCost, id);
    postJournal(d, `Üretim tamamlama · ${id}`, id, [
      { account: "152", debit: materialCost, credit: 0 },
      { account: "150", debit: 0, credit: materialCost },
    ]);
    order.status = "Tamamlandı";
    order.result = { date: today(), good, rejected, materialCost, unitCost, consumption };
    return id;
  }, id);
}

/* İK */

export function saveEmployee(input: Omit<Employee, "id"> & { id?: string }) {
  return command("hr.write", "Personel kaydet", (d) => {
    if (input.id) {
      Object.assign(find(d.employees.find((e) => e.id === input.id), "Personel"), input);
      return input.id;
    }
    d.seq.PER = Math.max(d.seq.PER ?? 0, d.employees.length);
    const id = next(d, "PER", 3);
    d.employees.push({ ...input, id });
    return id;
  });
}

/** Çalışan kimliği istemci girdisinden değil, oturumdaki actor'dan alınır. */
export function requestOwnLeave(input: { type: "Yıllık" | "Mazeret" | "Hastalık"; start: string; end: string; note: string }) {
  return command(null, "İzin talebi", (d) => {
    const employee = find(d.employees.find((e) => e.id === actor.employeeId), "Personel");
    if (input.end < input.start) throw new DomainError("Bitiş tarihi başlangıçtan önce olamaz.");
    const days = workdays(input.start, input.end);
    if (days === 0) throw new DomainError("Seçilen aralıkta iş günü yok.");
    const overlap = d.leaves.some(
      (l) => l.employeeId === employee.id && l.status !== "Reddedildi" && l.start <= input.end && l.end >= input.start,
    );
    if (overlap) throw new DomainError("Bu tarihlerle çakışan bir izin kaydınız var.");
    if (input.type === "Yıllık") {
      const balance = leaveBalance(d, employee);
      if (days > balance.remaining - balance.pending) {
        throw new DomainError(`Kullanılabilir izin hakkı yetersiz: ${balance.remaining - balance.pending} gün.`);
      }
    }
    const id = next(d, "IZN");
    d.leaves.unshift({ ...input, id, employeeId: employee.id, days, status: "Bekliyor" });
    return id;
  });
}

export function decideLeave(id: string, decision: "Onaylandı" | "Reddedildi", note: string) {
  return command("leave.decide", `İzin kararı: ${decision}`, (d) => {
    const leave = find(d.leaves.find((l) => l.id === id), "İzin talebi");
    if (leave.status !== "Bekliyor") throw new DomainError("Bu talep zaten karara bağlanmış.");
    if (leave.employeeId === actor.employeeId) throw new DomainError("Kendi izin talebinizi onaylayamazsınız.");
    if (decision === "Reddedildi" && !note.trim()) throw new DomainError("Ret gerekçesi zorunlu.");
    if (decision === "Onaylandı" && leave.type === "Yıllık") {
      const employee = find(d.employees.find((e) => e.id === leave.employeeId), "Personel");
      if (leave.days > leaveBalance(d, employee).remaining) throw new DomainError("Çalışanın izin hakkı yetersiz.");
    }
    leave.status = decision;
    leave.decidedBy = actor.name;
    leave.decisionNote = note;
    return id;
  }, id);
}

export function addTimeEntry(employeeId: string, entryDate: string, hours: number, overtime: number) {
  return command("hr.write", "Çalışma kaydı", (d) => {
    positive(hours, "Çalışma saati");
    if (hours > 12 || overtime < 0 || overtime > 6) throw new DomainError("Saat değerleri geçerli aralıkta değil.");
    if (d.timeEntries.some((t) => t.employeeId === employeeId && t.date === entryDate)) {
      throw new DomainError("Bu tarih için kayıt zaten var.");
    }
    const id = next(d, "MES");
    d.timeEntries.unshift({ id, employeeId, date: entryDate, hours, overtime });
    return id;
  }, employeeId);
}

/* Enerji */

export function recordElectricity(input: { period: string; source: string; meterStart: number | null; meterEnd: number | null; estimate: number | null }) {
  return command("energy.write", "Elektrik kaydı", (d) => {
    const id = next(d, "ENJ", 3);
    const base = { id, period: input.period, source: input.source, kind: "Elektrik" as const, unit: "kWh" as const };
    if (input.meterStart !== null && input.meterEnd !== null) {
      if (input.meterEnd < input.meterStart) throw new DomainError("Son sayaç değeri ilk değerden küçük olamaz.");
      const qty = round4(input.meterEnd - input.meterStart);
      d.observations.unshift({ ...base, status: "Measured", qty, basis: `Sayaç farkı: ${input.meterEnd} − ${input.meterStart}` });
    } else if (input.estimate !== null) {
      positive(input.estimate, "Tahmini tüketim");
      d.observations.unshift({ ...base, status: "Estimated", qty: input.estimate, basis: "Kullanıcı tahmini" });
    } else {
      d.observations.unshift({ ...base, status: "Unknown", qty: null, basis: "Veri girilmedi" });
    }
    return id;
  });
}

export function recordTransport(input: { date: string; vehicle: string; route: string; km: number; litersPer100: number }) {
  return command("energy.write", "Nakliye kaydı", (d) => {
    positive(input.km, "Mesafe");
    positive(input.litersPer100, "Yakıt tüketimi");
    const observationId = next(d, "ENJ", 3);
    d.observations.unshift({
      id: observationId,
      period: input.date.slice(0, 7),
      source: `${input.vehicle} yakıt`,
      kind: "Yakıt",
      unit: "L",
      status: "Estimated",
      qty: round4((input.km * input.litersPer100) / 100),
      basis: `${input.km} km × ${input.litersPer100} L/100 km`,
    });
    d.transportLegs.unshift({ ...input, id: next(d, "NAK", 3), observationId });
    return observationId;
  });
}

export function allocateEnergy(observationId: string, targetType: "Üretim" | "Depo" | "Sevkiyat", target: string, qty: number) {
  return command("energy.write", "Enerji dağıt", (d) => {
    positive(qty, "Dağıtım miktarı");
    const observation = find(d.observations.find((o) => o.id === observationId), "Enerji kaydı");
    if (observation.replacedBy) throw new DomainError("Yerine yeni kayıt girilmiş tahmin dağıtılamaz.");
    if (observation.qty === null) throw new DomainError("Miktarı bilinmeyen kayıt dağıtılamaz.");
    if (round4(allocatedQty(d, observationId) + qty) > observation.qty) {
      throw new DomainError("Dağıtım, kaynak miktarını aşıyor.");
    }
    const id = next(d, "DAG", 3);
    d.allocations.push({ id, observationId, targetType, target, qty });
    return id;
  }, observationId);
}

export function replaceEstimate(observationId: string, measured: number) {
  return command("energy.write", "Tahmini gerçek ölçümle değiştir", (d) => {
    positive(measured, "Ölçülen miktar");
    const old = find(d.observations.find((o) => o.id === observationId), "Enerji kaydı");
    if (old.status === "Measured" || old.replacedBy) throw new DomainError("Yalnızca aktif tahmin veya bilinmeyen kayıt değiştirilebilir.");
    const id = next(d, "ENJ", 3);
    old.replacedBy = id;
    d.observations.unshift({ ...old, id, status: "Measured", qty: measured, basis: `${old.id} yerine ölçüm`, replaces: old.id, replacedBy: undefined });
    d.allocations.filter((a) => a.observationId === old.id).forEach((a) => {
      a.observationId = id;
    });
    if (allocatedQty(d, id) > measured) throw new DomainError("Mevcut dağıtımlar ölçülen miktarı aşıyor.");
    return id;
  }, observationId);
}

/* Sentetik geçmiş: gerçek komutlardan geçtiği için stok ve muhasebe tutarlı başlar. */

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
      applyMovement({ type: "Giriş", productId, warehouseId, qty, unitCost, reason: "Açılış stoğu" }),
    );
  });

  as("purchasing", "2026-10-01", () => {
    createOrder({ kind: "purchase", partnerId: "TED-001", warehouseId: "DEP-URT", note: "Ekim tabla alımı", lines: [{ productId: "HM-100", qty: 100, price: 860, vat }] });
    submitPurchase("SAS-0001", 1);
    createOrder({ kind: "purchase", partnerId: "TED-002", warehouseId: "DEP-URT", note: "Ayak stoğu takviyesi", lines: [{ productId: "HM-110", qty: 400, price: 125, vat }] });
    submitPurchase("SAS-0002", 1);
  });
  as("manager", "2026-10-02", () => {
    decidePurchase("SAS-0001", "Onaylandı", "Bütçe uygun.", 2);
    decidePurchase("SAS-0002", "Onaylandı", "", 2);
  });
  as("warehouse", "2026-10-05", () => {
    fulfilOrder("SAS-0001", { "HM-100": 100 });
    fulfilOrder("SAS-0002", { "HM-110": 250 });
  });
  as("finance", "2026-10-06", () => postInvoice("SAS-0001"));
  as("finance", "2026-10-16", () =>
    recordPayment({ kind: "Ödeme", partnerId: "TED-001", amount: 60000, method: "Banka", allocations: [{ invoiceId: "ALF-0001", amount: 60000 }] }),
  );

  as("sales", "2026-10-07", () => {
    createOrder({ kind: "sales", partnerId: "MUS-001", warehouseId: "DEP-MRK", note: "", lines: [{ productId: "MM-200", qty: 12, price: 4850, vat }, { productId: "TC-300", qty: 10, price: 690, vat }] });
    createOrder({ kind: "sales", partnerId: "MUS-003", warehouseId: "DEP-MRK", note: "Showroom yenileme", lines: [{ productId: "MM-210", qty: 30, price: 2950, vat }] });
  });
  as("warehouse", "2026-10-09", () => {
    fulfilOrder("SAT-0001", { "MM-200": 12, "TC-300": 10 });
    fulfilOrder("SAT-0002", { "MM-210": 20 });
  });
  as("finance", "2026-10-12", () => {
    postInvoice("SAT-0001");
    postInvoice("SAT-0002");
    postManualJournal("Ekim ofis kirası", [{ account: "770", debit: 42000, credit: 0 }, { account: "102", debit: 0, credit: 42000 }]);
  });
  as("finance", "2026-10-28", () =>
    recordPayment({ kind: "Tahsilat", partnerId: "MUS-001", amount: 78120, method: "Banka", allocations: [{ invoiceId: "FAT-0001", amount: 78120 }] }),
  );

  as("production", "2026-10-14", () => createProductionOrder("REC-200", 100, "DEP-URT"));
  as("production", "2026-10-20", () =>
    completeProduction("URT-0001", 98, 2, { "HM-100": 101, "HM-110": 404, "HM-120": 100 }),
  );

  as("purchasing", "2026-11-10", () => {
    createOrder({ kind: "purchase", partnerId: "TED-003", warehouseId: "DEP-URT", note: "Sandalye üretimi için", lines: [{ productId: "HM-130", qty: 200, price: 165, vat }, { productId: "HM-140", qty: 80, price: 215, vat }] });
    submitPurchase("SAS-0003", 1);
    createOrder({ kind: "purchase", partnerId: "TED-002", warehouseId: "DEP-URT", note: "", lines: [{ productId: "HM-120", qty: 200, price: 47, vat }] });
  });
  as("sales", "2026-11-12", () =>
    createOrder({ kind: "sales", partnerId: "MUS-002", warehouseId: "DEP-MRK", note: "Yeni ofis katı", lines: [{ productId: "MM-200", qty: 20, price: 4700, vat }] }),
  );
  as("production", "2026-11-13", () => {
    createProductionOrder("REC-200", 40, "DEP-URT");
    createProductionOrder("REC-210", 120, "DEP-URT");
  });

  as("sales", "2026-10-01", () => requestOwnLeave({ type: "Yıllık", start: "2026-10-13", end: "2026-10-15", note: "Aile ziyareti" }));
  as("hr", "2026-10-02", () => decideLeave("IZN-0001", "Onaylandı", ""));
  as("production", "2026-11-02", () => requestOwnLeave({ type: "Yıllık", start: "2026-11-09", end: "2026-11-11", note: "" }));
  as("hr", "2026-11-03", () => decideLeave("IZN-0002", "Reddedildi", "Yoğun üretim dönemi."));
  as("employee", "2026-11-16", () => requestOwnLeave({ type: "Yıllık", start: "2026-11-23", end: "2026-11-25", note: "Kişisel işler" }));
  as("warehouse", "2026-11-17", () => requestOwnLeave({ type: "Mazeret", start: "2026-11-27", end: "2026-11-27", note: "Resmî randevu" }));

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

bootstrap();
