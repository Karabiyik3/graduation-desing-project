/**
 * Live-mode data layer: converts ERP API responses into the Db shape the screens use and
 * turns screen commands into API commands (requestId + data). Permission, version, stock and
 * accounting rules are enforced by the backend; this file only maps data.
 */
import type { Permission } from "@/data/permissions";
import type {
  Account,
  Actor,
  AppUser,
  AuditEvent,
  Bom,
  Db,
  Employee,
  EnergyAllocation,
  EnergyObservation,
  Journal,
  JournalLine,
  LeaveRequest,
  Movement,
  Order,
  OrderKind,
  OrderStatus,
  Partner,
  Product,
  ProductType,
  ProductionOrder,
  Role,
  TimeEntry,
  Warehouse,
  ProductionPlan,
} from "@/data/types";
import { ApiError, api } from "@/lib/api";
import { round2, round4 } from "@/lib/format";

export class LiveError extends Error {}

/* Identity and permission mapping */

export interface Me {
  id: string;
  displayName: string;
  version: number;
  roles: string[];
  permissions: string[];
  employeeId: string | null;
}

const ROLE_BY_NAME: Record<string, Role> = {
  Administrator: "admin",
  Manager: "manager",
  "Sales Officer": "sales",
  "Purchasing Officer": "purchasing",
  "Warehouse Officer": "warehouse",
  Accountant: "finance",
  "Production Planner": "production",
  "HR Officer": "hr",
  Employee: "employee",
};
const ROLE_NAME = Object.fromEntries(Object.entries(ROLE_BY_NAME).map(([name, role]) => [role, name])) as Record<Role, string>;
const ROLE_PRIORITY: Role[] = ["admin", "manager", "finance", "hr", "production", "warehouse", "purchasing", "sales", "employee"];

const CAPABILITY_MAP: Record<string, Permission[]> = {
  "users.manage": ["users.manage"],
  "audit.read": ["audit.read"],
  "inventory.master": ["catalog.read", "catalog.write"],
  "inventory.read": ["catalog.read", "stock.read"],
  "inventory.move": ["stock.move"],
  "commerce.sales": ["sales.read", "sales.write", "partners.read", "partners.write"],
  "commerce.purchase": ["purchase.read", "purchase.write", "partners.read", "partners.write"],
  "commerce.purchase-draft": ["purchase.read"],
  "commerce.approve": ["purchase.read", "purchase.decide"],
  "commerce.deliver": ["sales.read", "sales.deliver"],
  "commerce.receive": ["purchase.read", "purchase.receive"],
  "commerce.summary": ["sales.read", "purchase.read"],
  "finance.post": ["finance.read", "finance.write"],
  "finance.detail": ["finance.read"],
  "production.manage": ["production.read", "production.write"],
  "production.detail": ["production.read"],
  "hr.manage": ["hr.read", "hr.write", "hr.salary", "leave.decide"],
  "hr.recruit": ["recruit.manage"],
  "energy.read": ["energy.read"],
  "energy.batch": ["energy.read", "energy.write"],
  "energy.warehouse": ["energy.read", "energy.write"],
};

export function permissionsOf(me: Me): Set<Permission> {
  return new Set(me.permissions.flatMap((code) => CAPABILITY_MAP[code] ?? []));
}

export function primaryRole(roles: string[]): Role | null {
  const mapped = roles.map((name) => ROLE_BY_NAME[name]).filter(Boolean);
  return ROLE_PRIORITY.find((role) => mapped.includes(role)) ?? null;
}

/* ID mapping: screens use readable codes (product code, order no.) as identifiers. */

const guidByKey = new Map<string, string>();
const keyByGuid = new Map<string, string>();
const versions = new Map<string, number>();
const orderLines = new Map<string, Map<string, string>>(); // order guid → product guid → line guid
let me: Me | null = null;
const raw = {
  observations: new Map<string, ObservationDetail>(),
  transferMovements: [] as string[],
  productionGuids: [] as string[],
  cashAccount: null as string | null,
  bankAccount: null as string | null,
};

function bind(kind: string, key: string, guid: string, version?: number) {
  guidByKey.set(`${kind}:${key}`, guid);
  keyByGuid.set(guid, key);
  if (version !== undefined) versions.set(guid, version);
  return key;
}
/** Readable code (product code, order no.) for an API id, or the id itself when unknown. */
export const keyOf = (guid: string | null | undefined) => (guid ? (keyByGuid.get(guid) ?? guid) : "");
export function guidOf(kind: string, key: string) {
  const guid = guidByKey.get(`${kind}:${key}`);
  if (!guid) throw new LiveError(`Record not found: ${key}`);
  return guid;
}
/** API id for a readable code, or null when the record is not loaded (AI insight panels). */
export const apiIdOf = (kind: string, key: string) => guidByKey.get(`${kind}:${key}`) ?? null;
/** Raw ERP capability codes from /me; the server still re-checks every call. */
export const apiCapabilities = () => new Set(me?.permissions ?? []);
const versionOf = (guid: string) => versions.get(guid) ?? 1;
const short = (guid: string) => guid.slice(0, 8).toUpperCase();
const day = (iso: string | null | undefined) => (iso ? iso.slice(0, 10) : "");

/* API helpers */

interface Page<T> {
  items: T[];
  totalCount?: number;
  total?: number;
}

async function all<T>(path: string): Promise<T[]> {
  const out: T[] = [];
  for (let page = 1; page <= 50; page += 1) {
    const result = await api.get<Page<T>>(`${path}${path.includes("?") ? "&" : "?"}page=${page}&pageSize=100`);
    out.push(...result.items);
    if (result.items.length === 0 || out.length >= (result.totalCount ?? result.total ?? 0)) break;
  }
  return out;
}

/** Returns the fallback for forbidden or missing resources; other errors are rethrown. */
async function maybe<T>(enabled: boolean, load: () => Promise<T>, fallback: T): Promise<T> {
  if (!enabled) return fallback;
  try {
    return await load();
  } catch (error) {
    if (error instanceof ApiError && (error.status === 403 || error.status === 404)) return fallback;
    throw error;
  }
}

const MESSAGES: Record<string, string> = {
  permission_denied: "You are not authorised to perform this action.",
  mfa_required: "Turn on two-step verification under Account security and sign in again with your code to use this area.",
  duplicate_record: "This record already exists.",
  invalid_transport_source: "A transport record must be linked to a warehouse transfer.",
  insufficient_stock: "Insufficient stock.",
  insufficient_leave: "Insufficient leave balance.",
  leave_overlap: "You already have leave that overlaps these dates.",
  leave_already_decided: "This request has already been decided.",
  invalid_order_state: "The order is not in a valid state for this action.",
  excess_return: "Only delivered or received, not yet invoiced quantity can be returned.",
  order_not_editable: "The order can no longer be edited.",
  excess_invoice_quantity: "The invoice exceeds the uninvoiced delivered quantity.",
  batch_already_completed: "This order is already completed.",
  last_administrator: "At least one active system administrator must remain.",
  employee_not_linked: "Your account is not linked to an active employee record.",
  source_correction_required: "An entry linked to a source document cannot be reversed here.",
  overlapping_energy_source: "An active record already exists for this scope and period; replace it with a measurement.",
  excess_energy_allocation: "Allocation exceeds the source quantity.",
  invalid_supersession: "Only an active estimate or unknown record in the same period can be replaced.",
};

function toError(error: unknown): Error {
  if (error instanceof ApiError) {
    const code = error.problem.code ?? "";
    if (MESSAGES[code]) return new LiveError(MESSAGES[code]);
    if (error.status === 409 && /version|concurrency|stale/i.test(code)) {
      return new LiveError("The record changed after you opened it. Review the latest version and try again.");
    }
    if (error.status === 401) return new LiveError("Your session has expired. Please sign in again.");
    if (error.status === 403) return new LiveError(MESSAGES.permission_denied);
    return new LiveError(error.problem.detail || error.problem.title);
  }
  if (error instanceof TypeError) return new LiveError("Could not reach the ERP API.");
  return error instanceof Error ? error : new LiveError("The action could not be completed.");
}

/* Response shapes */

interface ProductDto { id: string; code: string; name: string; unit: string; reorderLevel: number; active: boolean; version: number; salePrice?: number; binLocation?: string | null; purchaseUnit?: string | null; purchaseFactor?: number }
interface WarehouseDto { id: string; code: string; name: string; active: boolean; version: number; city?: string | null }
interface StockDto { productId: string; warehouseId: string; quantity: number; averageCost: number | null }
interface StockLineDto { id: string; movementId: string; productId: string; warehouseId: string; signedQuantity: number; signedValue: number; createdAt: string; movementKind?: string }
interface PartnerDto { id: string; kind: string; code: string; name: string; active: boolean; version: number; taxNumber?: string | null; city?: string | null; paymentTermDays?: number; creditLimit?: number; discountRate?: number }
interface OrderDto { id: string; number: string; kind: string; partnerId: string; status: string; net: number; tax: number; version: number; createdAt?: string | null; warehouseId?: string | null; note?: string | null; validUntil?: string | null; cancelReason?: string | null; currency?: string; exchangeRate?: number }
interface OrderLineDto { id: string; productId: string; quantity: number; unitPrice?: number; demoTaxRate?: number; fulfilled: number }
interface AccountDto { id: string; code: string; name: string; kind: string }
interface JournalSummary { id: string; reference: string; sourceType: string; sourceId: string; postedAt: string; reason: string; reversalOf: string | null; reversedBy: string | null }
interface JournalDetail { journal: JournalSummary; lines: { accountCode: string; debit: number; credit: number; costCenter?: string | null }[] }
interface InvoiceDto { id: string; number: string; kind: string; partnerId: string; orderId: string; receiptId: string | null; journalId: string; createdAt?: string; dueDate?: string | null }
interface InvoiceLineDto { productId: string; quantity: number; unitPrice: number; demoTaxRate: number }
interface CreditNoteDto { id: string; number: string; invoiceId: string; partnerId: string; reason: string; total: number; warehouseId: string | null; createdAt: string; lines: { productId: string; quantity: number; unitPrice: number; demoTaxRate: number }[] }
interface PaymentDto { id: string; partnerId: string; amount: number; journalId: string; createdAt: string }
interface RecipeDto { id: string; productId: string; recipeVersion: string; active: boolean }
interface BatchDto { id: string; number: string; bomId: string; warehouseId: string; planned: number; accepted: number; rejected: number; status: string; totalCost: number; version: number; createdAt?: string; rejectReason?: string | null; workCenterId?: string | null; plannedStart?: string | null; plannedHours?: number }
interface ConsumptionDto { productionOrderId: string; productId: string; plannedQuantity: number; actualQuantity: number }
interface EmployeeDto { id: string; code: string; userId: string | null; name: string; demoBaseSalary: number; leaveAllowance: number; active: boolean; version: number; department?: string | null; title?: string | null; hireDate?: string | null }
interface LeaveDto { id: string; employeeId: string; startDate: string; endDate: string; workingDays: number; category: string; status: string; version: number }
interface TimeDto { employeeId: string; day: string; kind: string; hours: number }
export interface PayrollDraftDto { id: string; period: string; revision: number; base: number; overtime: number; demoDeductions: number; gross: number; net: number }
interface WorkCenterDto { id: string; code: string; name: string; hoursPerDay: number; active: boolean; version: number }
interface InspectionDto { id: string; productionOrderId: string | null; receiptId: string | null; result: "Passed" | "Failed"; note: string | null; createdAt: string; createdBy: string | null }
interface PurchaseRequestDto { id: string; number: string; productId: string; quantity: number; reason: string; status: "Open" | "Ordered" | "Rejected"; orderId: string | null; decisionNote: string | null; version: number; createdAt: string; createdBy: string | null }
interface BudgetDto { id: string; accountId: string; period: string; amount: number; version: number }
interface UserDto { id: string; displayName: string; active: boolean; version: number; roles?: string[]; email?: string | null }
interface AuditDto { id: string; actorId: string | null; operation: string; targetType: string | null; targetId: string | null; requestId: string | null; outcome: string; occurredAt: string; metadata?: unknown }

/** Field changes the server recorded for a command, as "Entity: Field old → new". */
function auditChanges(metadata: unknown): string {
  let value = metadata;
  if (typeof value === "string") {
    try { value = JSON.parse(value); } catch { return ""; }
  }
  const changes = (value as { changes?: { entity: string; fields: Record<string, (string | null)[]> }[] } | null)?.changes ?? [];
  return changes
    .map((c) => `${c.entity}: ${Object.entries(c.fields).map(([field, [from, to]]) => `${field} ${from ?? "∅"} → ${to ?? "∅"}`).join(", ")}`)
    .join("; ");
}
interface ObservationDetail {
  id: string; version: number; carrier: string; unit: string; quantity: number | null; startAt: string; endAt: string; evidenceStatus: string;
  sourceKey: string; sourceMetadata: string; supersedesId: string | null; active: boolean;
  allocations: { productionOrderId: string | null; warehouseId: string | null; legId: string | null; quantity: number; basis: string }[];
}

const ORDER_STATUS: Record<string, OrderStatus> = {
  Quote: "Quote",
  Draft: "Draft",
  PendingApproval: "Pending Approval",
  Approved: "Approved",
  Confirmed: "Approved",
  Rejected: "Rejected",
  Fulfilled: "Completed",
  Cancelled: "Cancelled",
};
const LEAVE_STATUS: Record<string, LeaveRequest["status"]> = { Pending: "Pending", Approved: "Approved", Rejected: "Rejected" };
const ACCOUNT_KIND: Record<string, Account["type"]> = { Asset: "Asset", Cash: "Asset", Liability: "Liability", Equity: "Liability", Income: "Revenue", Expense: "Expense", Clearing: "Expense" };
const LEAVE_TYPES: LeaveRequest["type"][] = ["Annual", "Personal", "Sick"];

export function emptyDb(): Db {
  return {
    seq: {}, users: [], products: [], warehouses: [], balances: [], movements: [], partners: [], orders: [], invoices: [], payments: [],
    accounts: [], journals: [], boms: [], productionOrders: [], employees: [], leaves: [], timeEntries: [], observations: [],
    allocations: [], transportLegs: [], audit: [], creditNotes: [], workCenters: [], inspections: [], purchaseRequests: [], budgets: [], attachments: [],
  };
}

/* Loading */

export async function loadLive(): Promise<{ me: Me; actor: Actor; db: Db }> {
  try {
    return await load();
  } catch (error) {
    throw toError(error);
  }
}

async function load() {
  const current = await api.get<Me>("/v1/me");
  me = current;
  const has = (...codes: string[]) => codes.some((code) => current.permissions.includes(code));
  const finance = has("finance.detail");
  const today = new Date();
  const timeFrom = new Date(today.getTime() - 120 * 86_400_000).toLocaleDateString("sv-SE");
  const timeTo = today.toLocaleDateString("sv-SE");

  const [products, warehouses, stock, stockLines, partners, orders, fulfilment, accounts, journals, invoices, payments, recipes, batches, consumption, employees, leaves, ownLeaves, ownContext, users, audit, creditNotes] =
    await Promise.all([
      maybe(has("inventory.master", "inventory.read"), () => all<ProductDto>("/v1/products"), []),
      maybe(has("inventory.master", "inventory.read"), () => all<WarehouseDto>("/v1/warehouses"), []),
      maybe(has("inventory.read"), () => all<StockDto>("/v1/inventory"), []),
      maybe(has("inventory.read"), () => all<StockLineDto>("/v1/stock-movements"), []),
      maybe(has("commerce.sales", "commerce.purchase", "commerce.purchase-draft"), () => all<PartnerDto>("/v1/partners"), []),
      maybe(has("commerce.sales", "commerce.purchase", "commerce.summary"), () => all<OrderDto>("/v1/orders"), []),
      maybe(has("commerce.deliver", "commerce.receive"), () => all<{ id: string }>("/v1/fulfilment/orders"), []),
      maybe(has("finance.post", "finance.detail"), () => api.get<AccountDto[]>("/v1/accounts"), []),
      maybe(finance, () => all<JournalSummary>("/v1/journals"), []),
      maybe(finance, () => all<InvoiceDto>("/v1/invoices"), []),
      maybe(finance, () => all<PaymentDto>("/v1/finance/reports?kind=CashMovements&from=2000-01-01T00:00:00Z&to=2100-01-01T00:00:00Z"), []),
      maybe(has("production.manage", "production.detail"), () => all<RecipeDto>("/v1/recipes"), []),
      maybe(has("production.manage", "production.detail"), () => all<BatchDto>("/v1/production-orders"), []),
      maybe(has("production.detail"), () => all<ConsumptionDto>("/v1/production/reports"), []),
      maybe(has("hr.manage"), () => all<EmployeeDto>("/v1/employees"), []),
      maybe(has("hr.manage"), () => all<LeaveDto>("/v1/leave-requests"), []),
      maybe(has("hr.own") && !!current.employeeId, () => all<LeaveDto>("/v1/me/leave-requests"), []),
      maybe(has("hr.own") && !!current.employeeId, () => api.get<{ allowance: number }>(`/v1/me/leave-context?year=${today.getFullYear()}`), null),
      maybe(has("users.manage"), () => all<UserDto>("/v1/users"), []),
      maybe(has("audit.read"), () => api.get<Page<AuditDto>>("/v1/audit?page=1&pageSize=100").then((p) => p.items), []),
      maybe(finance, () => all<CreditNoteDto>("/v1/credit-notes"), []),
    ]);

  const [workCenters, inspections, requests, budgets] = await Promise.all([
    maybe(has("production.manage", "production.detail"), () => api.get<WorkCenterDto[]>("/v1/work-centers"), []),
    maybe(has("production.manage", "production.detail", "commerce.receive"), () => api.get<InspectionDto[]>("/v1/quality-inspections"), []),
    maybe(has("inventory.read", "production.manage", "hr.own", "commerce.purchase", "commerce.purchase-draft"), () => api.get<PurchaseRequestDto[]>("/v1/purchase-requests"), []),
    maybe(has("finance.post", "finance.detail", "finance.summary"), () => api.get<BudgetDto[]>(`/v1/budgets?year=${today.getFullYear()}`), []),
  ]);

  // Details: order lines, journal lines, recipe components.
  const orderDetailAllowed = (kind: string) => has(kind === "Sales" ? "commerce.sales" : "commerce.purchase");
  const [orderDetails, fulfilmentDetails, journalDetails, invoiceDetails, paymentDetails, recipeDetails, timeEntries, observations] = await Promise.all([
    Promise.all(orders.filter((o) => orderDetailAllowed(o.kind)).map((o) => api.get<{ order: OrderDto; lines: OrderLineDto[] }>(`/v1/orders/${o.id}`))),
    Promise.all(
      fulfilment
        .filter((f) => !orders.some((o) => o.id === f.id && orderDetailAllowed(o.kind)))
        .map((f) => api.get<{ id: string; number: string; kind: string; status: string; version: number; lines: OrderLineDto[] }>(`/v1/fulfilment/orders/${f.id}`)),
    ),
    Promise.all(journals.map((j) => api.get<JournalDetail>(`/v1/journals/${j.id}`))),
    Promise.all(invoices.map((i) => api.get<{ lines: InvoiceLineDto[] }>(`/v1/invoices/${i.id}`).then((r) => [i.id, r.lines] as const))),
    Promise.all(payments.map((p) => api.get<{ payment: { cashAccountId: string }; allocations: { invoiceId: string; amount: number }[] }>(`/v1/payments/${p.id}`).then((r) => [p.id, r] as const))),
    Promise.all(recipes.map((r) => api.get<{ components: { componentId: string; quantityPerUnit: number }[] }>(`/v1/recipes/${r.id}`).then((d) => [r.id, d.components] as const))),
    Promise.all(employees.map((e) => all<TimeDto>(`/v1/time-entries?employeeId=${e.id}&from=${timeFrom}&to=${timeTo}`))),
    maybe(has("energy.read", "energy.batch", "energy.warehouse"), () => all<ObservationDetail>("/v1/energy/observations"), []),
  ]);

  guidByKey.clear();
  keyByGuid.clear();
  versions.clear();
  orderLines.clear();
  const d = emptyDb();

  // Product type is derived from recipes: recipe output = finished good, component = raw material, others = trading good.
  const outputs = new Set(recipes.map((r) => r.productId));
  const components = new Set(recipeDetails.flatMap(([, list]) => list.map((c) => c.componentId)));
  const typeOf = (id: string): ProductType => (outputs.has(id) ? "Finished Good" : components.has(id) ? "Raw Material" : "Trading Good");

  d.products = products.map<Product>((p) => ({
    id: bind("product", p.code, p.id, p.version), name: p.name, type: typeOf(p.id), unit: p.unit, reorderLevel: p.reorderLevel, salePrice: p.salePrice ?? 0, active: p.active,
    binLocation: p.binLocation ?? undefined, purchaseUnit: p.purchaseUnit ?? undefined, purchaseFactor: p.purchaseFactor ?? 1,
  }));
  d.warehouses = warehouses.map<Warehouse>((w) => ({ id: bind("warehouse", w.code, w.id, w.version), name: w.name, city: w.city ?? "", active: w.active }));
  d.balances = stock.map((b) => ({ productId: keyOf(b.productId), warehouseId: keyOf(b.warehouseId), qty: b.quantity, avgCost: b.averageCost ?? 0 }));

  raw.transferMovements = [...new Set(stockLines.filter((l) => l.movementKind === "Transfer").map((l) => l.movementId))].reverse();
  d.movements = stockLines
    .map<Movement>((l) => {
      const quantity = Math.abs(l.signedQuantity);
      const incoming = l.signedQuantity > 0;
      return {
        id: short(l.id), date: day(l.createdAt), productId: keyOf(l.productId), warehouseId: keyOf(l.warehouseId), qty: quantity,
        type: l.movementKind === "Reversal" ? "Adjustment" : l.movementKind === "Transfer" ? (incoming ? "Transfer In" : "Transfer Out") : incoming ? "In" : "Out",
        unitCost: quantity ? round4(Math.abs(l.signedValue) / quantity) : 0, source: short(l.movementId),
      };
    })
    .reverse();

  d.partners = partners.map<Partner>((p) => ({
    id: bind("partner", p.code, p.id, p.version), name: p.name, kind: p.kind === "Customer" ? "Customer" : "Supplier", taxNo: p.taxNumber ?? "", city: p.city ?? "", termDays: p.paymentTermDays ?? 30, creditLimit: p.creditLimit ?? 0, discountRate: p.discountRate ?? 0, active: p.active,
  }));

  d.accounts = accounts.map((a) => {
    bind("account", a.code, a.id);
    if (a.code === "CASH") raw.cashAccount = a.id;
    if (a.code === "BANK") raw.bankAccount = a.id;
    return { code: a.code, name: a.name, type: ACCOUNT_KIND[a.kind] ?? "Asset" };
  });

  // Orders and invoices
  const firstWarehouse = d.warehouses.find((w) => w.active)?.id ?? "";
  const invoicedQty = new Map<string, number>(); // order guid + product guid
  const invoiceLines = new Map(invoiceDetails);
  invoices.forEach((inv) => invoiceLines.get(inv.id)?.forEach((l) => {
    const k = `${inv.orderId}:${l.productId}`;
    invoicedQty.set(k, (invoicedQty.get(k) ?? 0) + l.quantity);
  }));

  function toOrder(o: { id: string; number: string; kind: string; partnerId?: string; status: string; version: number; net?: number; tax?: number; createdAt?: string | null; warehouseId?: string | null; note?: string | null; validUntil?: string | null; cancelReason?: string | null; currency?: string; exchangeRate?: number }, lines?: OrderLineDto[]): Order {
    const kind: OrderKind = o.kind === "Sales" ? "sales" : "purchase";
    bind("order", o.number, o.id, o.version);
    const byProduct = new Map<string, string>();
    lines?.forEach((l) => byProduct.set(l.productId, l.id));
    orderLines.set(o.id, byProduct);
    const mapped = lines
      ? lines.map((l) => ({
          productId: keyOf(l.productId), qty: l.quantity, price: l.unitPrice ?? 0, vat: round2((l.demoTaxRate ?? 0) * 100),
          fulfilled: l.fulfilled, invoiced: invoicedQty.get(`${o.id}:${l.productId}`) ?? 0,
        }))
      : [{ productId: "Order total", qty: 1, price: o.net ?? 0, vat: o.net ? round2(((o.tax ?? 0) / o.net) * 100) : 0, fulfilled: 0, invoiced: 0 }];
    let status = ORDER_STATUS[o.status] ?? "Draft";
    if (status === "Approved" && mapped.some((l) => l.fulfilled > 0)) status = "Partial";
    return {
      id: o.number, kind, partnerId: keyOf(o.partnerId), warehouseId: o.warehouseId ? keyOf(o.warehouseId) : firstWarehouse, date: day(o.createdAt), status, version: o.version,
      createdBy: "", note: o.note ?? "", lines: mapped, decisions: [], fulfilments: [], returns: [],
      validUntil: o.validUntil ?? undefined, cancelReason: o.cancelReason ?? undefined, currency: o.currency ?? "TRY", exchangeRate: o.exchangeRate ?? 1,
    };
  }

  const detailById = new Map(orderDetails.map((x) => [x.order.id, x.lines]));
  d.orders = [
    ...orders.map((o) => toOrder(o, detailById.get(o.id))),
    ...fulfilmentDetails.map((f) => toOrder(f, f.lines)),
  ].reverse();

  // Return history for orders that have moved goods.
  const returnsAllowed = (kind: OrderKind) => has(kind === "sales" ? "commerce.sales" : "commerce.purchase", kind === "sales" ? "commerce.deliver" : "commerce.receive");
  await Promise.all(
    d.orders
      .filter((o) => returnsAllowed(o.kind) && ["Approved", "Partial", "Completed"].includes(o.status))
      .map(async (o) => {
        const guid = guidOf("order", o.id);
        const productByLine = new Map([...(orderLines.get(guid) ?? new Map<string, string>())].map(([product, line]) => [line, product]));
        const rows = await maybe(true, () => api.get<{ id: string; reason: string; createdAt: string; lines: { orderLineId: string; quantity: number }[] }[]>(`/v1/orders/${guid}/returns`), []);
        o.returns = rows.map((r) => ({
          id: short(r.id), date: day(r.createdAt), reason: r.reason,
          lines: r.lines.map((l) => ({ productId: keyOf(productByLine.get(l.orderLineId)), qty: l.quantity })),
        }));
      }),
  );

  d.journals = journalDetails.map<Journal>(({ journal: j, lines }) => {
    const reference = j.reference || short(j.id);
    const id = bind("journal", guidByKey.has(`journal:${reference}`) ? `${reference}-${short(j.id)}` : reference, j.id);
    return {
      id, date: day(j.postedAt), description: j.reason, source: j.sourceType === "Manual" ? "Manual" : j.sourceType,
      lines: lines.map<JournalLine>((l) => ({ account: l.accountCode, debit: l.debit, credit: l.credit, costCenter: l.costCenter ?? undefined })), reversalOf: j.reversalOf ?? undefined,
      reversedBy: j.reversedBy ?? undefined,
    };
  });
  d.journals.forEach((j) => {
    j.reversalOf = j.reversalOf ? keyOf(j.reversalOf) : undefined;
    j.reversedBy = j.reversedBy ? keyOf(j.reversedBy) : undefined;
  });
  const journalDate = new Map(journals.map((j) => [j.id, day(j.postedAt)]));

  d.invoices = invoices
    .map((inv) => {
      const date = day(inv.createdAt) || journalDate.get(inv.journalId) || "";
      const due = inv.dueDate ? null : date ? new Date(`${date}T12:00:00`) : null;
      due?.setDate(due.getDate() + 30);
      return {
        id: bind("invoice", inv.number, inv.id), kind: (inv.kind === "Sale" ? "sales" : "purchase") as OrderKind, partnerId: keyOf(inv.partnerId), orderId: keyOf(inv.orderId),
        date, dueDate: inv.dueDate ?? (due ? due.toLocaleDateString("sv-SE") : ""), journalId: keyOf(inv.journalId),
        lines: (invoiceLines.get(inv.id) ?? []).map((l) => ({
          productId: keyOf(l.productId),
          description: d.products.find((p) => p.id === keyOf(l.productId))?.name ?? keyOf(l.productId), qty: l.quantity, price: l.unitPrice, vat: round2(l.demoTaxRate * 100),
        })),
      };
    })
    .reverse();

  d.creditNotes = creditNotes
    .map((c) => ({
      id: bind("credit-note", c.number, c.id), invoiceId: keyOf(c.invoiceId), partnerId: keyOf(c.partnerId), date: day(c.createdAt), reason: c.reason, total: c.total,
      warehouseId: c.warehouseId ? keyOf(c.warehouseId) : undefined,
      lines: c.lines.map((l) => ({ productId: keyOf(l.productId), qty: l.quantity, price: l.unitPrice, vat: round2(l.demoTaxRate * 100) })),
    }))
    .reverse();

  const paymentInfo = new Map(paymentDetails);
  const partnerKind = new Map(partners.map((p) => [p.id, p.kind]));
  d.payments = payments
    .map((p) => ({
      id: bind("payment", `ODM-${short(p.id)}`, p.id), kind: (partnerKind.get(p.partnerId) === "Customer" ? "Collection" : "Payment") as "Collection" | "Payment",
      partnerId: keyOf(p.partnerId), date: day(p.createdAt), amount: p.amount,
      method: (paymentInfo.get(p.id)?.payment.cashAccountId === raw.bankAccount ? "Bank" : "Cash") as "Bank" | "Cash",
      allocations: (paymentInfo.get(p.id)?.allocations ?? []).map((a) => ({ invoiceId: keyOf(a.invoiceId), amount: a.amount })),
    }))
    .reverse();

  // Production
  const componentsOf = new Map(recipeDetails);
  d.boms = recipes.map<Bom>((r) => ({
    id: bind("recipe", `${keyOf(r.productId)}-v${r.recipeVersion}`, r.id), productId: keyOf(r.productId), version: Number.parseInt(r.recipeVersion, 10) || 1,
    outputQty: 1, active: r.active, components: (componentsOf.get(r.id) ?? []).map((c) => ({ productId: keyOf(c.componentId), qty: c.quantityPerUnit })),
  }));
  raw.productionGuids = batches.map((b) => b.id).reverse();
  d.productionOrders = batches
    .map<ProductionOrder>((b) => {
      const bom = d.boms.find((x) => x.id === keyOf(b.bomId));
      const done = b.status === "Completed";
      return {
        id: bind("batch", b.number, b.id, b.version), bomId: keyOf(b.bomId), productId: bom?.productId ?? "", qty: b.planned, warehouseId: keyOf(b.warehouseId), date: day(b.createdAt),
        status: done ? "Completed" : "Planned",
        workCenterId: b.workCenterId ?? undefined, plannedStart: b.plannedStart ?? undefined, plannedHours: b.plannedHours ?? 0,
        result: done
          ? {
              date: "", good: b.accepted, rejected: b.rejected, rejectReason: b.rejectReason ?? undefined, materialCost: b.totalCost, unitCost: b.accepted ? round4(b.totalCost / b.accepted) : 0,
              consumption: consumption.filter((c) => c.productionOrderId === b.id).map((c) => ({ productId: keyOf(c.productId), planned: c.plannedQuantity, actual: c.actualQuantity, unitCost: 0 })),
            }
          : undefined,
      };
    })
    .reverse();

  // HR
  d.employees = employees.map<Employee>((e) => ({
    id: bind("employee", e.code, e.id, e.version), name: e.name, department: e.department ?? "", title: e.title ?? "", hireDate: e.hireDate ?? "", salary: e.demoBaseSalary, leaveEntitlement: e.leaveAllowance, active: e.active,
  }));
  employees.forEach((e) => guidByKey.set(`employee-user:${e.code}`, e.userId ?? ""));
  if (current.employeeId && !keyByGuid.has(current.employeeId)) {
    bind("employee", current.employeeId, current.employeeId);
    d.employees.push({
      id: current.employeeId, name: current.displayName, department: "", title: "", hireDate: "", salary: 0, leaveEntitlement: ownContext?.allowance ?? 0, active: true,
    });
  }
  const leaveRows = new Map<string, LeaveDto>();
  [...leaves, ...ownLeaves].forEach((l) => leaveRows.set(l.id, l));
  d.leaves = [...leaveRows.values()]
    .sort((a, b) => b.startDate.localeCompare(a.startDate))
    .map<LeaveRequest>((l) => ({
      id: bind("leave", `IZN-${short(l.id)}`, l.id, l.version), employeeId: keyOf(l.employeeId), start: l.startDate, end: l.endDate, days: l.workingDays, note: "",
      type: LEAVE_TYPES.includes(l.category as LeaveRequest["type"]) ? (l.category as LeaveRequest["type"]) : "Annual", status: LEAVE_STATUS[l.status] ?? "Pending",
    }));
  const days = new Map<string, TimeEntry>();
  timeEntries.flat().forEach((t) => {
    const k = `${t.employeeId}:${t.day}`;
    const row = days.get(k) ?? { id: `MES-${short(t.employeeId)}-${t.day}`, employeeId: keyOf(t.employeeId), date: t.day, hours: 0, overtime: 0 };
    if (t.kind === "Overtime") row.overtime += t.hours;
    else row.hours += t.hours;
    days.set(k, row);
  });
  d.timeEntries = [...days.values()].sort((a, b) => b.date.localeCompare(a.date));

  // Users and audit
  d.users = users.map<AppUser>((u) => ({
    id: bind("user", u.id, u.id, u.version), name: u.displayName, email: u.email ?? "", active: u.active, employeeId: "",
    role: primaryRole(u.id === current.id ? current.roles : (u.roles ?? [])),
  }));
  const userName = new Map(users.map((u) => [u.id, u.displayName]));
  d.audit = audit.map<AuditEvent>((a) => ({
    id: a.id, at: a.occurredAt, actor: a.actorId ? (userName.get(a.actorId) ?? short(a.actorId)) : "—", role: a.actorId === current.id ? primaryRole(current.roles) : null,
    action: a.operation, reference: a.targetId ? `${a.targetType ?? ""} ${keyOf(a.targetId)}`.trim() : (a.targetType ?? "—"),
    outcome: a.outcome === "Succeeded" ? "Success" : "Rejected", detail: a.outcome === "Succeeded" ? auditChanges(a.metadata) : a.outcome, correlationId: a.requestId ?? "",
  }));

  // Energy: only sources whose full scope the user can see are listed.
  raw.observations = new Map();
  const found = observations;
  found.forEach((o) => {
    raw.observations.set(o.id, o);
    bind("observation", `ENJ-${short(o.id)}`, o.id, o.version);
  });
  d.observations = found.map<EnergyObservation>((o) => ({
    id: keyOf(o.id), period: o.startAt.slice(0, 7), source: o.sourceKey.split(":")[0] || o.sourceKey, kind: o.carrier === "Fuel" ? "Fuel" : "Electricity",
    unit: o.unit === "L" ? "L" : "kWh", status: o.evidenceStatus as EnergyObservation["status"], qty: o.quantity, basis: evidence(o),
    replaces: o.supersedesId ? keyOf(o.supersedesId) : undefined,
    replacedBy: found.find((x) => x.supersedesId === o.id) ? keyOf(found.find((x) => x.supersedesId === o.id)!.id) : undefined,
  }));
  d.allocations = found.flatMap((o) =>
    o.allocations.map<EnergyAllocation>((a, index) => ({
      id: `DAG-${short(o.id)}-${index + 1}`, observationId: keyOf(o.id), qty: a.quantity,
      targetType: a.productionOrderId ? "Production" : a.warehouseId ? "Warehouse" : "Shipment", target: keyOf(a.productionOrderId ?? a.warehouseId ?? a.legId),
    })),
  );

  d.workCenters = workCenters.map((w) => ({ id: bind("workcenter", w.code, w.id, w.version), name: w.name, hoursPerDay: w.hoursPerDay, active: w.active }));
  d.productionOrders.forEach((o) => { if (o.workCenterId) o.workCenterId = keyOf(o.workCenterId); });
  d.inspections = inspections
    .filter((i) => i.productionOrderId)
    .map((i) => ({ id: short(i.id), productionOrderId: keyOf(i.productionOrderId), result: i.result, note: i.note ?? "", date: day(i.createdAt), by: i.createdBy ? (userName.get(i.createdBy) ?? (i.createdBy === current.id ? current.displayName : "—")) : "—" }));
  d.purchaseRequests = requests.map((r) => ({
    id: bind("request", r.number, r.id, r.version), productId: keyOf(r.productId), qty: r.quantity, reason: r.reason, status: r.status, orderId: r.orderId ? keyOf(r.orderId) : undefined,
    decisionNote: r.decisionNote ?? undefined, date: day(r.createdAt), version: r.version,
    requestedBy: r.createdBy ? (userName.get(r.createdBy) ?? (r.createdBy === current.id ? current.displayName : "—")) : "—",
  }));
  d.budgets = budgets.map((b) => ({ account: keyOf(b.accountId), period: b.period, amount: b.amount }));

  const role = primaryRole(current.roles) ?? "employee";
  const actor: Actor = { name: current.displayName, email: "", role, employeeId: current.employeeId ? keyOf(current.employeeId) : "" };
  return { me: current, actor, db: d };
}

function evidence(o: ObservationDetail) {
  try {
    const value = (JSON.parse(o.sourceMetadata) as { evidence?: string }).evidence;
    return value || "API record";
  } catch {
    return "API record";
  }
}

/* Commands */

let reload: () => Promise<void> = async () => {};
export function onLiveChange(fn: () => Promise<void>) {
  reload = fn;
}
/** Re-reads screen data after a change made outside the command helpers (e.g. an AI proposal confirmation). */
export const refreshLive = () => reload();

async function command<T>(method: "post" | "put", path: string, data: unknown): Promise<T> {
  let result: T;
  try {
    result = await api[method]<T>(`/v1${path}`, { requestId: crypto.randomUUID(), data });
  } catch (error) {
    throw toError(error);
  }
  await reload();
  return result;
}

const code = (prefix: string) => `${prefix}-${Date.now().toString(36).toUpperCase()}${Math.random().toString(36).slice(2, 4).toUpperCase()}`;
const has = (capability: string) => !!me?.permissions.includes(capability);
const monthRange = (period: string) => {
  const start = new Date(`${period}-01T00:00:00Z`);
  const end = new Date(start);
  end.setUTCMonth(end.getUTCMonth() + 1);
  return { startAt: start.toISOString(), endAt: end.toISOString() };
};

export const live = {
  async saveProduct(input: Product, isNew: boolean) {
    const data = { id: null, expectedVersion: null, code: input.id, name: input.name, unit: input.unit, reorderLevel: input.reorderLevel, active: input.active, salePrice: input.salePrice,
      binLocation: input.binLocation || null, purchaseUnit: input.purchaseUnit || null, purchaseFactor: input.purchaseUnit ? (input.purchaseFactor ?? 1) : 1 };
    if (isNew) await command("post", "/products", data);
    else {
      const guid = guidOf("product", input.id);
      await command("put", `/products/${guid}`, { ...data, id: guid, expectedVersion: versionOf(guid) });
    }
    return input.id;
  },

  async saveWarehouse(input: Warehouse, isNew: boolean) {
    const data = { id: null, expectedVersion: null, code: input.id, name: input.name, active: input.active, city: input.city || null };
    if (isNew) await command("post", "/warehouses", data);
    else {
      const guid = guidOf("warehouse", input.id);
      await command("put", `/warehouses/${guid}`, { ...data, id: guid, expectedVersion: versionOf(guid) });
    }
    return input.id;
  },

  async savePartner(input: Omit<Partner, "id"> & { id?: string }, existing: Partner[]) {
    const kind = input.kind === "Customer" ? "Customer" : "Supplier";
    const contact = "—";
    const details = { taxNumber: input.taxNo || null, city: input.city || null, paymentTermDays: input.termDays, creditLimit: input.kind === "Customer" ? (input.creditLimit ?? 0) : 0, discountRate: input.kind === "Customer" ? (input.discountRate ?? 0) : 0 };
    if (input.id) {
      const guid = guidOf("partner", input.id);
      await command("put", `/partners/${guid}`, { id: guid, expectedVersion: versionOf(guid), kind, code: input.id, name: input.name, contact, active: input.active, ...details });
      return input.id;
    }
    const prefix = input.kind === "Customer" ? "MUS" : "TED";
    const max = existing.map((p) => Number(p.id.match(new RegExp(`^${prefix}-(\\d+)$`))?.[1] ?? 0)).reduce((a, b) => Math.max(a, b), 0);
    const id = `${prefix}-${String(max + 1).padStart(3, "0")}`;
    await command("post", "/partners", { id: null, expectedVersion: null, kind, code: id, name: input.name, contact, active: input.active, ...details });
    return id;
  },

  async updateUser(id: string, patch: { role?: Role; active?: boolean }, users: AppUser[]) {
    const user = users.find((u) => u.id === id);
    if (!user) throw new LiveError("User not found.");
    if (id === me?.id) throw new LiveError("You cannot change your own role or status.");
    const role = patch.role ?? user.role;
    if (!role) throw new LiveError("This user has no role. Assign one first with “Change role”.");
    // The Employee role grants personal leave rights; it is kept when another role is chosen.
    const roles = role === "employee" ? [ROLE_NAME.employee] : [ROLE_NAME[role], ROLE_NAME.employee];
    await command("put", `/users/${id}/roles`, { expectedVersion: versionOf(id), active: patch.active ?? user.active, roles });
    return id;
  },

  async applyMovement(input: { type: "In" | "Out" | "Transfer"; productId: string; warehouseId: string; toWarehouseId?: string; qty: number; unitCost?: number; reason: string }) {
    const kind = input.type === "In" ? "In" : input.type === "Out" ? "Out" : "Transfer";
    const result = await command<{ id: string }>("post", "/stock-movements", {
      kind, warehouseId: guidOf("warehouse", input.warehouseId), targetWarehouseId: kind === "Transfer" && input.toWarehouseId ? guidOf("warehouse", input.toWarehouseId) : null,
      lines: [{ productId: guidOf("product", input.productId), quantity: input.qty, unitCost: input.unitCost ?? 0 }], reason: input.reason || "Manual movement",
    });
    return short(result.id);
  },

  async createOrder(input: { kind: OrderKind; partnerId: string; warehouseId: string; note: string; quote?: boolean; validUntil?: string; currency?: string; exchangeRate?: number; lines: { productId: string; qty: number; price: number; vat: number }[] }) {
    const number = code(input.kind === "sales" ? "SAT" : "SAS");
    await command("post", "/orders", {
      id: null, expectedVersion: null, number, kind: input.kind === "sales" ? "Sales" : "Purchase", partnerId: guidOf("partner", input.partnerId),
      lines: input.lines.map((l) => ({ productId: guidOf("product", l.productId), quantity: l.qty, unitPrice: l.price, demoTaxRate: round4(l.vat / 100) })),
      warehouseId: guidOf("warehouse", input.warehouseId), note: input.note || null, quote: !!input.quote,
      validUntil: input.quote && input.validUntil ? input.validUntil : null,
      currency: input.currency ?? "TRY", exchangeRate: input.currency && input.currency !== "TRY" ? input.exchangeRate : null,
    });
    return number;
  },

  async cancelOrder(id: string, expectedVersion: number, reason: string) {
    await command("post", `/orders/${guidOf("order", id)}/cancel`, { expectedVersion, reason });
    return id;
  },

  async confirmQuote(id: string, expectedVersion: number) {
    await command("post", `/sales-orders/${guidOf("order", id)}/confirm`, { expectedVersion });
    return id;
  },

  async returnOrder(order: Order, quantities: Record<string, number>, reason: string) {
    const guid = guidOf("order", order.id);
    const lines = orderLines.get(guid) ?? new Map<string, string>();
    const items = Object.entries(quantities)
      .filter(([, value]) => value > 0)
      .map(([productId, quantity]) => {
        const line = lines.get(guidOf("product", productId));
        if (!line) throw new LiveError("Order line not found.");
        return { orderLineId: line, quantity };
      });
    if (items.length === 0) throw new LiveError("Enter a quantity on at least one line.");
    const path = order.kind === "sales" ? `/sales-orders/${guid}/returns` : `/purchase-orders/${guid}/returns`;
    const result = await command<{ id: string }>("post", path, { expectedVersion: order.version, warehouseId: guidOf("warehouse", order.warehouseId), receiptId: null, lines: items, reason });
    return short(result.id);
  },

  async submitPurchase(id: string, expectedVersion: number) {
    await command("post", `/purchase-orders/${guidOf("order", id)}/submit`, { expectedVersion });
    return id;
  },

  async decidePurchase(id: string, decision: "Approved" | "Rejected", note: string, expectedVersion: number) {
    if (decision === "Rejected" && !note.trim()) throw new LiveError("A reason for rejection is required.");
    await command("post", `/purchase-orders/${guidOf("order", id)}/decision`, { expectedVersion, approve: decision === "Approved", reason: note.trim() || "Approved" });
    return id;
  },

  async fulfilOrder(order: Order, quantities: Record<string, number>, lots: Record<string, string> = {}) {
    const guid = guidOf("order", order.id);
    const lines = orderLines.get(guid) ?? new Map<string, string>();
    const items = Object.entries(quantities)
      .filter(([, value]) => value > 0)
      .map(([productId, quantity]) => {
        const line = lines.get(guidOf("product", productId));
        if (!line) throw new LiveError("Order line not found.");
        return { orderLineId: line, quantity, lot: lots[productId]?.trim() || null };
      });
    if (items.length === 0) throw new LiveError("Enter a quantity on at least one line.");
    const path = order.kind === "sales" ? `/sales-orders/${guid}/deliveries` : `/purchase-orders/${guid}/receipts`;
    const result = await command<{ id: string }>("post", path, { expectedVersion: order.version, warehouseId: guidOf("warehouse", order.warehouseId), lines: items });
    return short(result.id);
  },

  async issueCreditNote(invoiceId: string, quantities: Record<string, number>, reason: string, returnWarehouseId?: string) {
    const number = code("ALC");
    await command("post", `/invoices/${guidOf("invoice", invoiceId)}/credit-notes`, {
      number, reason,
      lines: Object.entries(quantities).filter(([, q]) => q > 0).map(([productId, quantity]) => ({ productId: guidOf("product", productId), quantity })),
      returnWarehouseId: returnWarehouseId ? guidOf("warehouse", returnWarehouseId) : null,
    });
    return number;
  },

  async postInvoice(order: Order) {
    const guid = guidOf("order", order.id);
    const partnerId = guidOf("partner", order.partnerId);
    const source = await api
      .get<{
        order: { order: OrderDto; lines: OrderLineDto[] };
        receipts: { id: string; lines: { orderLineId: string; quantity: number }[] }[];
        invoiced: { productId: string; receiptId: string | null; quantity: number }[];
      }>(`/v1/finance/sources/${guid}`)
      .catch((error: unknown) => {
        throw toError(error);
      });
    const lineById = new Map(source.order.lines.map((l) => [l.id, l]));
    const invoiced = (productId: string, receiptId: string | null) =>
      source.invoiced.filter((x) => x.productId === productId && x.receiptId === receiptId).reduce((s, x) => s + x.quantity, 0);
    const item = (l: OrderLineDto, quantity: number) => ({ productId: l.productId, quantity: round4(quantity), unitPrice: l.unitPrice ?? 0, demoTaxRate: l.demoTaxRate ?? 0 });
    const batches: { receiptId: string | null; lines: ReturnType<typeof item>[] }[] =
      order.kind === "sales"
        ? [{ receiptId: null, lines: source.order.lines.map((l) => item(l, l.fulfilled - invoiced(l.productId, null))).filter((l) => l.quantity > 0) }]
        : source.receipts.map((r) => ({
            receiptId: r.id,
            lines: r.lines
              .map((rl) => ({ line: lineById.get(rl.orderLineId)!, quantity: rl.quantity }))
              .filter((x) => x.line)
              .map((x) => item(x.line, x.quantity - invoiced(x.line.productId, r.id)))
              .filter((l) => l.quantity > 0),
          }));
    const pending = batches.filter((b) => b.lines.length > 0);
    if (pending.length === 0) throw new LiveError("There is no delivered or received quantity to invoice.");
    let version = source.order.order.version;
    let last = "";
    for (const batch of pending) {
      last = code(order.kind === "sales" ? "FAT" : "ALF");
      await command("post", "/invoices", {
        number: last, kind: order.kind === "sales" ? "Sale" : "Purchase", partnerId, orderId: guid, receiptId: batch.receiptId, expectedSourceVersion: version, lines: batch.lines,
      });
      version = versionOf(guid);
    }
    return last;
  },

  async recordPayment(input: { partnerId: string; amount: number; method: "Bank" | "Cash"; allocations: { invoiceId: string; amount: number }[] }) {
    const account = input.method === "Bank" ? raw.bankAccount : raw.cashAccount;
    if (!account) throw new LiveError(`${input.method} account not found. Run the demo seed to create it.`);
    const result = await command<{ id: string }>("post", "/payments", {
      partnerId: guidOf("partner", input.partnerId), cashAccountId: account, amount: input.amount,
      allocations: input.allocations.filter((a) => a.amount > 0).map((a) => ({ invoiceId: guidOf("invoice", a.invoiceId), amount: a.amount })),
    });
    return keyOf(result.id);
  },

  async createPurchaseRequest(productId: string, quantity: number, reason: string) {
    const result = await command<{ number: string }>("post", "/purchase-requests", { productId: guidOf("product", productId), quantity, reason });
    return result.number;
  },

  async orderPurchaseRequests(ids: string[], supplierId: string, prices: Record<string, number>, rows: { id: string; productId: string; version: number }[]) {
    const number = code("SAS");
    await command("post", "/purchase-requests/order", {
      number, supplierId: guidOf("partner", supplierId),
      items: ids.map((id) => {
        const row = rows.find((r) => r.id === id);
        if (!row) throw new LiveError("Request not found.");
        return { requestId: guidOf("request", id), expectedVersion: row.version, unitPrice: prices[row.productId] ?? 0, demoTaxRate: 0.2 };
      }),
    });
    return number;
  },

  async rejectPurchaseRequest(id: string, expectedVersion: number, reason: string) {
    await command("post", `/purchase-requests/${guidOf("request", id)}/reject`, { expectedVersion, approve: false, reason });
    return id;
  },

  async saveWorkCenter(input: { id: string; name: string; hoursPerDay: number; active: boolean }, isNew: boolean) {
    const guid = isNew ? null : guidOf("workcenter", input.id);
    await command("post", "/work-centers", { id: guid, expectedVersion: guid ? versionOf(guid) : null, code: input.id, name: input.name, hoursPerDay: input.hoursPerDay, active: input.active });
    return input.id;
  },

  async recordInspection(productionOrderId: string, result: "Passed" | "Failed", note: string) {
    const row = await command<{ id: string }>("post", "/quality-inspections", { productionOrderId: guidOf("batch", productionOrderId), receiptId: null, result, note: note.trim() || null });
    return short(row.id);
  },

  async saveBudget(account: string, period: string, amount: number) {
    await command("post", "/budgets", { accountId: guidOf("account", account), period, amount });
    return `${account} ${period}`;
  },

  async postManualJournal(description: string, lines: JournalLine[]) {
    const reference = code("YEV");
    await command("post", "/journals", {
      reference, reason: description,
      lines: lines.filter((l) => l.debit || l.credit).map((l) => ({ accountId: guidOf("account", l.account), debit: l.debit, credit: l.credit, costCenter: l.costCenter?.trim() || null })),
    });
    return reference;
  },

  async reverseJournal(id: string) {
    const result = await command<{ id: string }>("post", `/journals/${guidOf("journal", id)}/reversal`, { reason: `Reversal · ${id}` });
    return keyOf(result.id);
  },

  async saveBom(productId: string, outputQty: number, components: Bom["components"], boms: Bom[]) {
    const version = Math.max(0, ...boms.filter((b) => b.productId === productId).map((b) => b.version)) + 1;
    await command("post", "/recipes", {
      productId: guidOf("product", productId), version: String(version), laborPerUnit: 0, overheadPerUnit: 0,
      components: components.map((c) => ({ productId: guidOf("product", c.productId), quantityPerUnit: round4(c.qty / outputQty) })),
    });
    return `${productId}-v${version}`;
  },

  async createProductionOrder(bomId: string, quantity: number, warehouseId: string, plan: ProductionPlan = {}) {
    const number = code("URT");
    await command("post", "/production-orders", {
      number, recipeId: guidOf("recipe", bomId), warehouseId: guidOf("warehouse", warehouseId), quantity,
      workCenterId: plan.workCenterId || null, plannedStart: plan.plannedStart || null, plannedHours: plan.plannedHours ?? 0,
    });
    return number;
  },

  async completeProduction(id: string, good: number, rejected: number, actuals: Record<string, number>, rejectReason?: string) {
    const guid = guidOf("batch", id);
    await command("post", `/production-orders/${guid}/completion`, {
      expectedVersion: versionOf(guid), accepted: good, rejected, rejectReason: rejected > 0 ? rejectReason || null : null,
      consumption: Object.entries(actuals).map(([productId, quantity]) => ({ productId: guidOf("product", productId), quantity })),
    });
    return id;
  },

  async saveEmployee(input: Omit<Employee, "id"> & { id?: string }, employees: Employee[]) {
    const base = { name: input.name, demoBaseSalary: input.salary, leaveAllowance: input.leaveEntitlement, active: input.active,
      department: input.department || null, title: input.title || null, hireDate: input.hireDate || null };
    if (input.id) {
      const guid = guidOf("employee", input.id);
      const userId = guidByKey.get(`employee-user:${input.id}`) || null;
      await command("put", `/employees/${guid}`, { ...base, id: guid, expectedVersion: versionOf(guid), code: input.id, userId });
      return input.id;
    }
    const max = employees.map((e) => Number(e.id.match(/^PER-(\d+)$/)?.[1] ?? 0)).reduce((a, b) => Math.max(a, b), 0);
    const id = `PER-${String(max + 1).padStart(3, "0")}`;
    await command("post", "/employees", { ...base, id: null, expectedVersion: null, code: id, userId: null });
    return id;
  },

  async requestOwnLeave(input: { type: LeaveRequest["type"]; start: string; end: string }) {
    if (input.end < input.start) throw new LiveError("The end date cannot be before the start date.");
    const result = await command<{ id: string }>("post", "/me/leave-requests", { startDate: input.start, endDate: input.end, category: input.type });
    return keyOf(result.id);
  },

  async decideLeave(id: string, decision: "Approved" | "Rejected", note: string) {
    if (decision === "Rejected" && !note.trim()) throw new LiveError("A reason for rejection is required.");
    const guid = guidOf("leave", id);
    await command("post", `/leave-requests/${guid}/decision`, { expectedVersion: versionOf(guid), approve: decision === "Approved", reason: note.trim() || "Approved" });
    return id;
  },

  async addTimeEntry(employeeId: string, entryDate: string, hours: number, overtime: number) {
    const employee = guidOf("employee", employeeId);
    const entry = (kind: string, value: number, rate: number) =>
      api.post(`/v1/time-entries`, {
        requestId: crypto.randomUUID(),
        data: { id: null, expectedVersion: null, employeeId: employee, day: entryDate, kind, hours: value, overtimeRate: rate, reviewed: true },
      });
    try {
      await entry("Normal", hours, 0);
      if (overtime > 0) await entry("Overtime", overtime, 1.5);
    } catch (error) {
      throw toError(error);
    } finally {
      await reload();
    }
    return employeeId;
  },

  async recordElectricity(input: { period: string; source: string; meterStart: number | null; meterEnd: number | null; estimate: number | null }) {
    const measured = input.meterStart !== null && input.meterEnd !== null;
    const status = measured ? "Measured" : input.estimate !== null ? "Estimated" : "Unknown";
    const quantity = measured ? input.meterEnd! - input.meterStart! : input.estimate;
    if (measured && quantity! < 0) throw new LiveError("The end meter reading cannot be lower than the start reading.");
    const target = energyTarget(quantity ?? 0);
    const result = await command<{ id: string }>("post", "/energy/observations", {
      carrier: "Electricity", unit: "kWh", ...monthRange(input.period), evidenceStatus: status,
      quantity: measured ? null : quantity, openingReading: measured ? input.meterStart : null, closingReading: measured ? input.meterEnd : null,
      sourceKey: `${input.source}:${code("E")}`, sourceMetadata: measured ? `Meter difference: ${input.meterEnd} − ${input.meterStart}` : status === "Estimated" ? "User estimate" : "No data entered",
      supersedesId: null, expectedSourceVersion: null, factorId: null, allocations: [target],
    });
    return keyOf(result.id);
  },

  async recordTransport(input: { date: string; vehicle: string; route: string; km: number; litersPer100: number }) {
    const movementId = raw.transferMovements[0];
    if (!movementId) throw new LiveError("A transport record is linked to a warehouse transfer; record a stock transfer first.");
    const start = new Date(`${input.date}T08:00:00Z`);
    const result = await command<{ observationId: string }>("post", "/transport/legs", {
      reference: `${input.vehicle} · ${input.route}`.slice(0, 80), mode: "Road", startAt: start.toISOString(), endAt: new Date(start.getTime() + 8 * 3_600_000).toISOString(),
      distanceKm: input.km, rateLPer100Km: input.litersPer100, actualFuelLitres: null, sourceMetadata: `${input.km} km × ${input.litersPer100} L/100 km`,
      shares: [{ deliveryId: null, receiptId: null, movementId, share: 1, basis: "Single trip", transportedUnits: null, unit: null }],
    });
    return keyOf(result.observationId);
  },

  /** Latest backend payroll draft per employee for a yyyy-MM period. */
  async payrollDrafts(employeeIds: string[], period: string) {
    try {
      const rows = await Promise.all(employeeIds.map(async (id) => {
        const page = await api.get<{ items: PayrollDraftDto[] }>(`/v1/payroll-drafts?employeeId=${guidOf("employee", id)}&period=${period}&pageSize=100`);
        return [id, page.items.at(-1) ?? null] as const;
      }));
      return new Map(rows);
    } catch (error) {
      throw toError(error);
    }
  },

  /** Server calculation from reviewed time entries; the demo deduction is a flat share of base salary. */
  async calculatePayroll(employeeId: string, period: string, baseSalary: number, deductionRate: number) {
    const guid = guidOf("employee", employeeId);
    await command("post", "/payroll-drafts", { employeeId: guid, expectedEmployeeVersion: versionOf(guid), period, demoDeductions: round2(baseSalary * deductionRate) });
    return employeeId;
  },

  allocateEnergy(): never {
    throw new LiveError("The ERP API allocates energy when the record is created; allocations cannot be added to an existing record later.");
  },

  async replaceEstimate(observationId: string, measured: number) {
    const old = raw.observations.get(guidOf("observation", observationId));
    if (!old) throw new LiveError("Energy record not found.");
    const scope = (JSON.parse(old.sourceMetadata) as { scope: { productionOrderIds: string[]; warehouseIds: string[]; legIds: string[] } }).scope;
    const targets = [
      ...scope.productionOrderIds.map((id) => ({ productionOrderId: id, warehouseId: null, legId: null })),
      ...scope.warehouseIds.map((id) => ({ productionOrderId: null, warehouseId: id, legId: null })),
      ...scope.legIds.map((id) => ({ productionOrderId: null, warehouseId: null, legId: id })),
    ];
    const share = targets.length ? round4(measured / targets.length) : 0;
    const result = await command<{ id: string }>("post", "/energy/observations", {
      carrier: old.carrier, unit: old.unit, startAt: old.startAt, endAt: old.endAt, evidenceStatus: "Measured", quantity: measured, openingReading: null, closingReading: null,
      sourceKey: `${old.sourceKey.split(":")[0]}:${code("E")}`, sourceMetadata: `Measurement replacing ${observationId}`, supersedesId: old.id, expectedSourceVersion: old.version,
      factorId: null, allocations: targets.map((t) => ({ ...t, quantity: share, basis: "Measured value split evenly across scope" })),
    });
    return keyOf(result.id);
  },
};

/** Electricity source scope: first active warehouse with warehouse rights, latest production order with batch rights. */
function energyTarget(quantity: number) {
  const basis = "Entire source";
  if (has("energy.warehouse")) {
    const warehouse = [...guidByKey].find(([k]) => k.startsWith("warehouse:"))?.[1];
    if (warehouse) return { productionOrderId: null, warehouseId: warehouse, legId: null, quantity, basis };
  }
  if (has("energy.batch") && raw.productionGuids[0]) {
    return { productionOrderId: raw.productionGuids[0], warehouseId: null, legId: null, quantity, basis };
  }
  throw new LiveError("No authorised warehouse or production order was found for the energy record.");
}
