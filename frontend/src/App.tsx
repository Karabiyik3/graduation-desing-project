import { lazy, Suspense, type ReactElement } from "react";
import { Navigate, Route, Routes } from "react-router-dom";
import { AppLayout } from "@/components/layout/app-layout";
import type { Permission } from "@/data/permissions";
import { DATA_MODE, useAuth } from "@/hooks/use-auth";
import { AuditPage, UsersPage } from "@/pages/admin";
import { AssistantPage } from "@/pages/assistant";
import { CatalogPage, PartnersPage } from "@/pages/catalog";
import { OrderDetailPage, OrdersPage } from "@/pages/commerce";
import { DashboardPage } from "@/pages/dashboard";
import { AccountingPage, InvoiceDetailPage, InvoicesPage, PaymentsPage } from "@/pages/finance";
import { HrPage, MyLeavePage } from "@/pages/hr";
import { InventoryPage } from "@/pages/inventory";
import { LoginPage } from "@/pages/login";
import { ForbiddenPage, NotFoundPage } from "@/pages/not-found";
import { ProductionDetailPage, ProductionPage } from "@/pages/production";
import { SustainabilityPage } from "@/pages/sustainability";

const LiveEntry = lazy(() => import("@/live/workspace").then(module => ({ default: module.LiveEntry })));

function Guard({ permission, children }: { permission: Permission; children: ReactElement }) {
  const { can } = useAuth();
  return can(permission) ? children : <ForbiddenPage />;
}

function Protected() {
  const { actor, loading } = useAuth();
  if (loading) {
    return <div className="flex h-full items-center justify-center text-muted-foreground">Yükleniyor…</div>;
  }
  return actor ? <AppLayout /> : <Navigate to="/login" replace />;
}

const guarded: [string, Permission, ReactElement][] = [
  ["sales", "sales.read", <OrdersPage kind="sales" />],
  ["sales/:id", "sales.read", <OrderDetailPage kind="sales" />],
  ["purchasing", "purchase.read", <OrdersPage kind="purchase" />],
  ["purchasing/:id", "purchase.read", <OrderDetailPage kind="purchase" />],
  ["partners", "partners.read", <PartnersPage />],
  ["inventory", "stock.read", <InventoryPage />],
  ["catalog", "catalog.read", <CatalogPage />],
  ["invoices", "finance.read", <InvoicesPage />],
  ["invoices/:id", "finance.read", <InvoiceDetailPage />],
  ["payments", "finance.read", <PaymentsPage />],
  ["accounting", "finance.read", <AccountingPage />],
  ["production", "production.read", <ProductionPage />],
  ["production/:id", "production.read", <ProductionDetailPage />],
  ["hr", "hr.read", <HrPage />],
  ["sustainability", "energy.read", <SustainabilityPage />],
  ["admin/users", "users.manage", <UsersPage />],
  ["admin/audit", "audit.read", <AuditPage />],
];

export function App() {
  if (DATA_MODE === "live") return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/*" element={<Suspense fallback={<p className="p-6">Yükleniyor…</p>}><LiveEntry /></Suspense>} />
    </Routes>
  );
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/" element={<Protected />}>
        <Route index element={<DashboardPage />} />
        <Route path="my-leave" element={<MyLeavePage />} />
        <Route path="assistant" element={<AssistantPage />} />
        {guarded.map(([path, permission, element]) => (
          <Route key={path} path={path} element={<Guard permission={permission}>{element}</Guard>} />
        ))}
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  );
}
