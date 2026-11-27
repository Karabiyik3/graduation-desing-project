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
  | "Completed";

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
  lines: { productId: string; qty: number; unitCost: number }[];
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
}

export interface InvoiceLine {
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
  result?: {
    date: string;
    good: number;
    rejected: number;
    materialCost: number;
    unitCost: number;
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
}
