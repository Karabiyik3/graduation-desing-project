export type Role =
  | "admin"
  | "manager"
  | "sales"
  | "purchasing"
  | "warehouse"
  | "finance"
  | "production"
  | "hr"
  | "employee";

export interface Actor {
  name: string;
  email: string;
  role: Role;
  employeeId: string;
}

export interface AppUser extends Omit<Actor, "role"> {
  id: string;
  /** Empty in live mode when the API does not list the user's role. */
  role: Role | null;
  active: boolean;
}

export type ProductType = "Raw Material" | "Finished Good" | "Trading Good";

export interface Product {
  id: string;
  name: string;
  type: ProductType;
  unit: string;
  reorderLevel: number;
  salePrice: number;
  active: boolean;
  /** Shelf or bin inside the warehouse. */
  binLocation?: string;
  /** Unit the supplier sells in and how many stock units it holds. */
  purchaseUnit?: string;
  purchaseFactor?: number;
}

export interface Warehouse {
  id: string;
  name: string;
  city: string;
  active: boolean;
}

export interface Balance {
  productId: string;
  warehouseId: string;
  qty: number;
  avgCost: number;
}

export type MovementType = "In" | "Out" | "Transfer In" | "Transfer Out" | "Adjustment";

export interface Movement {
  id: string;
  date: string;
  type: MovementType;
  productId: string;
  warehouseId: string;
  qty: number;
  unitCost: number;
  source: string;
}

export interface Partner {
  id: string;
  name: string;
  kind: "Customer" | "Supplier";
  taxNo: string;
  city: string;
  termDays: number;
  /** Credit limit for customers in TRY; 0 or missing means no limit. */
  creditLimit?: number;
  /** Default sales discount for customers, 0 to 0.5. */
  discountRate?: number;
  active: boolean;
}

export type OrderKind = "sales" | "purchase";
export type OrderStatus =
  | "Quote"
  | "Draft"
  | "Pending Approval"
  | "Approved"
  | "Rejected"
  | "Partial"
  | "Completed"
  | "Cancelled";

export interface OrderLine {
  productId: string;
  qty: number;
  price: number;
  vat: number;
  fulfilled: number;
  invoiced: number;
}

export interface Fulfilment {
  id: string;
  date: string;
  by: string;
  lines: { productId: string; qty: number; unitCost: number; lot?: string }[];
}

export interface Order {
  id: string;
  kind: OrderKind;
  partnerId: string;
  warehouseId: string;
  date: string;
  status: OrderStatus;
  version: number;
  createdBy: string;
  note: string;
  lines: OrderLine[];
  decisions: { at: string; by: string; decision: "Approved" | "Rejected"; note: string }[];
  fulfilments: Fulfilment[];
  returns: { id: string; date: string; reason: string; lines: { productId: string; qty: number }[] }[];
  /** Last day a quote can be converted. */
  validUntil?: string;
  cancelReason?: string;
  /** Quoted currency; line prices are stored in TRY at this rate. */
  currency?: string;
  exchangeRate?: number;
}

export interface InvoiceLine {
  productId?: string;
  description: string;
  qty: number;
  price: number;
  vat: number;
}

export interface Invoice {
  id: string;
  kind: OrderKind;
  partnerId: string;
  orderId: string;
  date: string;
  dueDate: string;
  lines: InvoiceLine[];
  journalId: string;
}

/** Credit note against a sales invoice; it lowers the open balance and can bring goods back to stock. */
export interface CreditNote {
  id: string;
  invoiceId: string;
  partnerId: string;
  date: string;
  reason: string;
  lines: { productId: string; qty: number; price: number; vat: number }[];
  total: number;
  warehouseId?: string;
}

export interface Payment {
  id: string;
  kind: "Collection" | "Payment";
  partnerId: string;
  date: string;
  amount: number;
  method: "Bank" | "Cash";
  allocations: { invoiceId: string; amount: number }[];
}

export interface Account {
  code: string;
  name: string;
  type: "Asset" | "Liability" | "Revenue" | "Expense";
}

export interface JournalLine {
  account: string;
  debit: number;
  credit: number;
  costCenter?: string;
}

export interface Journal {
  id: string;
  date: string;
  description: string;
  source: string;
  lines: JournalLine[];
  reversalOf?: string;
  reversedBy?: string;
}

export interface Bom {
  id: string;
  productId: string;
  version: number;
  outputQty: number;
  active: boolean;
  components: { productId: string; qty: number }[];
}

export interface ProductionOrder {
  id: string;
  bomId: string;
  productId: string;
  qty: number;
  warehouseId: string;
  date: string;
  status: "Planned" | "Completed";
  workCenterId?: string;
  plannedStart?: string;
  plannedHours?: number;
  result?: {
    date: string;
    good: number;
    rejected: number;
    materialCost: number;
    unitCost: number;
    rejectReason?: string;
    consumption: { productId: string; planned: number; actual: number; unitCost: number }[];
  };
}

export interface Employee {
  id: string;
  name: string;
  department: string;
  title: string;
  hireDate: string;
  salary: number;
  leaveEntitlement: number;
  active: boolean;
}

export interface LeaveRequest {
  id: string;
  employeeId: string;
  type: "Annual" | "Personal" | "Sick";
  start: string;
  end: string;
  days: number;
  note: string;
  status: "Pending" | "Approved" | "Rejected";
  decidedBy?: string;
  decisionNote?: string;
}

export interface TimeEntry {
  id: string;
  employeeId: string;
  date: string;
  hours: number;
  overtime: number;
}

export type EnergyStatus = "Measured" | "Estimated" | "Unknown";

export interface EnergyObservation {
  id: string;
  period: string;
  source: string;
  kind: "Electricity" | "Fuel";
  unit: "kWh" | "L";
  status: EnergyStatus;
  qty: number | null;
  basis: string;
  replaces?: string;
  replacedBy?: string;
}

export interface EnergyAllocation {
  id: string;
  observationId: string;
  targetType: "Production" | "Warehouse" | "Shipment";
  target: string;
  qty: number;
}

export interface TransportLeg {
  id: string;
  date: string;
  vehicle: string;
  route: string;
  km: number;
  litersPer100: number;
  observationId: string;
}

export interface AuditEvent {
  id: string;
  at: string;
  actor: string;
  role: Role | null;
  action: string;
  reference: string;
  outcome: "Success" | "Rejected";
  detail: string;
  correlationId: string;
}

export interface Db {
  seq: Record<string, number>;
  users: AppUser[];
  products: Product[];
  warehouses: Warehouse[];
  balances: Balance[];
  movements: Movement[];
  partners: Partner[];
  orders: Order[];
  invoices: Invoice[];
  creditNotes: CreditNote[];
  payments: Payment[];
  accounts: Account[];
  journals: Journal[];
  boms: Bom[];
  productionOrders: ProductionOrder[];
  employees: Employee[];
  leaves: LeaveRequest[];
  timeEntries: TimeEntry[];
  observations: EnergyObservation[];
  allocations: EnergyAllocation[];
  transportLegs: TransportLeg[];
  audit: AuditEvent[];
  workCenters: WorkCenter[];
  inspections: QualityInspection[];
  purchaseRequests: PurchaseRequest[];
  budgets: BudgetLine[];
  attachments: Attachment[];
}

export interface WorkCenter {
  id: string;
  name: string;
  hoursPerDay: number;
  active: boolean;
}

/** Quality result for a completed production order; posted once. */
export interface QualityInspection {
  id: string;
  productionOrderId: string;
  result: "Passed" | "Failed";
  note: string;
  date: string;
  by: string;
}

export interface PurchaseRequest {
  id: string;
  productId: string;
  qty: number;
  reason: string;
  status: "Open" | "Ordered" | "Rejected";
  orderId?: string;
  decisionNote?: string;
  date: string;
  requestedBy: string;
  version: number;
}

/** Monthly budget of one account (period as yyyy-MM). */
export interface BudgetLine {
  account: string;
  period: string;
  amount: number;
}

export interface Attachment {
  id: string;
  targetType: "Invoice" | "Order" | "Employee";
  targetId: string;
  fileName: string;
  size: number;
  date: string;
  /** Demo mode keeps the file in memory. */
  dataUrl?: string;
}

/** Optional scheduling for a production order. */
export interface ProductionPlan {
  workCenterId?: string;
  plannedStart?: string;
  plannedHours?: number;
}
