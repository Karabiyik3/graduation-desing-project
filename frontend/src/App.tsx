import type { ReactElement } from "react";
import { Navigate, Route, Routes, useLocation } from "react-router-dom";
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
import { LiveModePage, LoginPage } from "@/pages/login";
import { ForbiddenPage, NotFoundPage } from "@/pages/not-found";
import { ProductionDetailPage, ProductionPage } from "@/pages/production";
import { JobPostingPage, RecruitmentPage } from "@/pages/recruitment";
import { SustainabilityPage } from "@/pages/sustainability";

function Guard({ permission, children }: { permission: Permission; children: ReactElement }) {
  const { can } = useAuth();
  return can(permission) ? children : <ForbiddenPage />;
}

function Protected() {
  const { actor, liveEmail, loading } = useAuth();
  const location = useLocation();
  if (loading) {
    return (
      <div className="flex h-full flex-col items-center justify-center gap-3 text-muted-foreground" role="status">
        <span className="size-6 animate-spin rounded-full border-2 border-border border-t-primary" aria-hidden />
        <span className="text-[13px]">Loading your workspace…</span>
      </div>
    );
  }
  if (actor) return <AppLayout />;
  if (DATA_MODE === "live" && liveEmail) return <LiveModePage />;
  // Links from e-mails open the record after sign-in.
  return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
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
  ["recruitment", "recruit.manage", <RecruitmentPage />],
  ["recruitment/:id", "recruit.manage", <JobPostingPage />],
  ["sustainability", "energy.read", <SustainabilityPage />],
  ["admin/users", "users.manage", <UsersPage />],
  ["admin/audit", "audit.read", <AuditPage />],
];

export function App() {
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
