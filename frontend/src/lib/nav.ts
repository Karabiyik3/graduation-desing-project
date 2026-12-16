import {
  BookOpen,
  Bot,
  Boxes,
  BriefcaseBusiness,
  CalendarDays,
  ChartColumn,
  ClipboardList,
  CreditCard,
  Factory,
  Handshake,
  KeyRound,
  LayoutDashboard,
  Leaf,
  Package,
  Receipt,
  ScrollText,
  ShieldCheck,
  ShoppingBag,
  Truck,
  UserCog,
  Users,
  type LucideIcon,
} from "lucide-react";
import type { Permission } from "@/data/permissions";

export interface NavItem {
  label: string;
  to: string;
  icon: LucideIcon;
  permission?: Permission;
}

export const NAV_GROUPS: { label: string; items: NavItem[] }[] = [
  {
    label: "General",
    items: [
      { label: "Dashboard", to: "/", icon: LayoutDashboard },
      { label: "My leave", to: "/my-leave", icon: CalendarDays },
      { label: "AI assistant", to: "/assistant", icon: Bot },
      { label: "Account security", to: "/account/security", icon: ShieldCheck },
    ],
  },
  {
    label: "Commerce",
    items: [
      { label: "Sales", to: "/sales", icon: Truck, permission: "sales.read" },
      { label: "Purchasing", to: "/purchasing", icon: ShoppingBag, permission: "purchase.read" },
      { label: "Purchase requests", to: "/purchase-requests", icon: ClipboardList },
      { label: "Partners", to: "/partners", icon: Handshake, permission: "partners.read" },
    ],
  },
  {
    label: "Inventory",
    items: [
      { label: "Stock levels", to: "/inventory", icon: Boxes, permission: "stock.read" },
      { label: "Products & warehouses", to: "/catalog", icon: Package, permission: "catalog.read" },
    ],
  },
  {
    label: "Finance",
    items: [
      { label: "Invoices", to: "/invoices", icon: Receipt, permission: "finance.read" },
      { label: "Payments", to: "/payments", icon: CreditCard, permission: "finance.read" },
      { label: "Accounting", to: "/accounting", icon: BookOpen, permission: "finance.read" },
      { label: "Reports", to: "/finance-reports", icon: ChartColumn, permission: "finance.read" },
    ],
  },
  {
    label: "Operations",
    items: [
      { label: "Production", to: "/production", icon: Factory, permission: "production.read" },
      { label: "Human resources", to: "/hr", icon: Users, permission: "hr.read" },
      { label: "Recruitment", to: "/recruitment", icon: BriefcaseBusiness, permission: "recruit.manage" },
      { label: "Sustainability", to: "/sustainability", icon: Leaf, permission: "energy.read" },
    ],
  },
  {
    label: "Administration",
    items: [
      { label: "Users", to: "/admin/users", icon: UserCog, permission: "users.manage" },
      { label: "Permissions", to: "/admin/permissions", icon: KeyRound, permission: "users.manage" },
      { label: "Audit log", to: "/admin/audit", icon: ScrollText, permission: "audit.read" },
    ],
  },
];
