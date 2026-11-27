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

export const can = (role: Role, permission: Permission) => ROLE_PERMISSIONS[role].includes(permission);
