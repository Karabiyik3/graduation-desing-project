import {
  BookOpen,
  Bot,
  Boxes,
  CalendarDays,
  CreditCard,
  Factory,
  Handshake,
  LayoutDashboard,
  Leaf,
  Package,
  Receipt,
  ScrollText,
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
    label: "Genel",
    items: [
      { label: "Panel", to: "/", icon: LayoutDashboard },
      { label: "İzinlerim", to: "/my-leave", icon: CalendarDays },
      { label: "AI Asistan", to: "/assistant", icon: Bot },
    ],
  },
  {
    label: "Ticaret",
    items: [
      { label: "Satış", to: "/sales", icon: Truck, permission: "sales.read" },
      { label: "Satın Alma", to: "/purchasing", icon: ShoppingBag, permission: "purchase.read" },
      { label: "İş Ortakları", to: "/partners", icon: Handshake, permission: "partners.read" },
    ],
  },
  {
    label: "Stok",
    items: [
      { label: "Stok Durumu", to: "/inventory", icon: Boxes, permission: "stock.read" },
      { label: "Ürün ve Depo", to: "/catalog", icon: Package, permission: "catalog.read" },
    ],
  },
  {
    label: "Finans",
    items: [
      { label: "Faturalar", to: "/invoices", icon: Receipt, permission: "finance.read" },
      { label: "Ödemeler", to: "/payments", icon: CreditCard, permission: "finance.read" },
      { label: "Muhasebe", to: "/accounting", icon: BookOpen, permission: "finance.read" },
    ],
  },
  {
    label: "Operasyon",
    items: [
      { label: "Üretim", to: "/production", icon: Factory, permission: "production.read" },
      { label: "İnsan Kaynakları", to: "/hr", icon: Users, permission: "hr.read" },
      { label: "Sürdürülebilirlik", to: "/sustainability", icon: Leaf, permission: "energy.read" },
    ],
  },
  {
    label: "Yönetim",
    items: [
      { label: "Kullanıcılar", to: "/admin/users", icon: UserCog, permission: "users.manage" },
      { label: "İşlem Geçmişi", to: "/admin/audit", icon: ScrollText, permission: "audit.read" },
    ],
  },
];
