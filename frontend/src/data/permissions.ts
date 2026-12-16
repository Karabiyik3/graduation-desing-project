import type { Role } from "@/data/types";

export type Permission =
  | "users.manage"
  | "audit.read"
  | "catalog.read"
  | "catalog.write"
  | "partners.read"
  | "partners.write"
  | "sales.read"
  | "sales.write"
  | "sales.deliver"
  | "purchase.read"
  | "purchase.write"
  | "purchase.decide"
  | "purchase.receive"
  | "stock.read"
  | "stock.move"
  | "finance.read"
  | "finance.write"
  | "production.read"
  | "production.write"
  | "hr.read"
  | "hr.write"
  | "hr.salary"
  | "leave.decide"
  | "recruit.manage"
  | "energy.read"
  | "energy.write";

export const ROLE_LABELS: Record<Role, string> = {
  admin: "System Administrator",
  manager: "General Manager",
  sales: "Sales Officer",
  purchasing: "Purchasing Officer",
  warehouse: "Warehouse Officer",
  finance: "Accountant",
  production: "Production Planner",
  hr: "HR Officer",
  employee: "Employee",
};

const ROLE_PERMISSIONS: Record<Role, Permission[]> = {
  admin: ["users.manage", "audit.read", "catalog.read", "catalog.write", "partners.read", "partners.write"],
  manager: [
    "audit.read",
    "catalog.read",
    "partners.read",
    "sales.read",
    "purchase.read",
    "purchase.decide",
    "stock.read",
    "finance.read",
    "production.read",
    "hr.read",
    "leave.decide",
    "energy.read",
  ],
  sales: ["catalog.read", "partners.read", "partners.write", "sales.read", "sales.write", "stock.read"],
  purchasing: ["catalog.read", "partners.read", "partners.write", "purchase.read", "purchase.write", "stock.read"],
  warehouse: [
    "catalog.read",
    "catalog.write",
    "sales.read",
    "sales.deliver",
    "purchase.read",
    "purchase.receive",
    "stock.read",
    "stock.move",
    "energy.read",
    "energy.write",
  ],
  finance: ["partners.read", "sales.read", "purchase.read", "finance.read", "finance.write", "stock.read"],
  production: ["catalog.read", "production.read", "production.write", "stock.read", "energy.read", "energy.write"],
  hr: ["hr.read", "hr.write", "hr.salary", "leave.decide", "recruit.manage"],
  employee: [],
};

/** What each permission allows, in the order the permission screen lists them. */
export const PERMISSION_LABELS: Record<Permission, string> = {
  "users.manage": "Manage users and roles",
  "audit.read": "Read the audit log",
  "catalog.read": "View products and warehouses",
  "catalog.write": "Edit products and warehouses",
  "partners.read": "View customers and suppliers",
  "partners.write": "Edit customers and suppliers",
  "sales.read": "View sales orders",
  "sales.write": "Create quotes and sales orders",
  "sales.deliver": "Deliver sales orders",
  "purchase.read": "View purchase orders",
  "purchase.write": "Create purchase drafts",
  "purchase.decide": "Approve or reject purchases",
  "purchase.receive": "Receive goods",
  "stock.read": "View stock levels",
  "stock.move": "Enter stock movements and counts",
  "finance.read": "View invoices, payments and reports",
  "finance.write": "Issue invoices, record payments, post entries",
  "production.read": "View recipes and production orders",
  "production.write": "Plan and complete production",
  "hr.read": "View staff and leave",
  "hr.write": "Edit staff and time entries",
  "hr.salary": "See salaries and payroll drafts",
  "leave.decide": "Approve or reject leave",
  "recruit.manage": "Manage postings and candidates",
  "energy.read": "View energy records",
  "energy.write": "Enter and allocate energy records",
};

export const can = (role: Role, permission: Permission) => ROLE_PERMISSIONS[role].includes(permission);
