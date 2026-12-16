import { lazy, Suspense, type ComponentType, type ReactElement } from "react";
import { Navigate, Route, Routes, useLocation } from "react-router-dom";
import { AppLayout } from "@/components/layout/app-layout";
import type { Permission } from "@/data/permissions";
import { DATA_MODE, useAuth } from "@/hooks/use-auth";
import { LiveModePage, LoginPage } from "@/pages/login";
import { ForbiddenPage, NotFoundPage } from "@/pages/not-found";

/* Pages load on demand so the first screen downloads less code. */
const page = <K extends string>(load: () => Promise<Record<K, ComponentType<any>>>, name: K) =>
  lazy(() => load().then((m) => ({ default: m[name] })));
const DashboardPage = page(() => import("@/pages/dashboard"), "DashboardPage");
const MyLeavePage = page(() => import("@/pages/hr"), "MyLeavePage");
const HrPage = page(() => import("@/pages/hr"), "HrPage");
const AssistantPage = page(() => import("@/pages/assistant"), "AssistantPage");
const OrdersPage = page(() => import("@/pages/commerce"), "OrdersPage");
const OrderDetailPage = page(() => import("@/pages/commerce"), "OrderDetailPage");
const PartnersPage = page(() => import("@/pages/catalog"), "PartnersPage");
const CatalogPage = page(() => import("@/pages/catalog"), "CatalogPage");
const PartnerDetailPage = page(() => import("@/pages/reports"), "PartnerDetailPage");
const FinanceReportsPage = page(() => import("@/pages/reports"), "FinanceReportsPage");
const InventoryPage = page(() => import("@/pages/inventory"), "InventoryPage");
const InvoicesPage = page(() => import("@/pages/finance"), "InvoicesPage");
const InvoiceDetailPage = page(() => import("@/pages/finance"), "InvoiceDetailPage");
const PaymentsPage = page(() => import("@/pages/finance"), "PaymentsPage");
const AccountingPage = page(() => import("@/pages/finance"), "AccountingPage");
const ProductionPage = page(() => import("@/pages/production"), "ProductionPage");
const ProductionDetailPage = page(() => import("@/pages/production"), "ProductionDetailPage");
const RecruitmentPage = page(() => import("@/pages/recruitment"), "RecruitmentPage");
const JobPostingPage = page(() => import("@/pages/recruitment"), "JobPostingPage");
const SustainabilityPage = page(() => import("@/pages/sustainability"), "SustainabilityPage");
const UsersPage = page(() => import("@/pages/admin"), "UsersPage");
const AuditPage = page(() => import("@/pages/admin"), "AuditPage");
const PermissionsPage = page(() => import("@/pages/admin"), "PermissionsPage");
const PurchaseRequestsPage = page(() => import("@/pages/requests"), "PurchaseRequestsPage");
const SecurityPage = page(() => import("@/pages/security"), "SecurityPage");
const MfaChallengePage = page(() => import("@/pages/security"), "MfaChallengePage");

function Guard({ permission, children }: { permission: Permission; children: ReactElement }) {
  const { can } = useAuth();
  return can(permission) ? children : <ForbiddenPage />;
}

function Protected() {
  const { actor, liveEmail, loading, mfaRequired } = useAuth();
  const location = useLocation();
  if (loading) {
    return (
      <div className="flex h-full flex-col items-center justify-center gap-3 text-muted-foreground" role="status">
        <span className="size-6 animate-spin rounded-full border-2 border-border border-t-primary" aria-hidden />
        <span className="text-[13px]">Loading your workspace…</span>
      </div>
    );
  }
  if (mfaRequired) return <Suspense fallback={null}><MfaChallengePage /></Suspense>;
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
  ["partners/:id", "partners.read", <PartnerDetailPage />],
  ["inventory", "stock.read", <InventoryPage />],
  ["catalog", "catalog.read", <CatalogPage />],
  ["invoices", "finance.read", <InvoicesPage />],
  ["invoices/:id", "finance.read", <InvoiceDetailPage />],
  ["payments", "finance.read", <PaymentsPage />],
  ["accounting", "finance.read", <AccountingPage />],
  ["finance-reports", "finance.read", <FinanceReportsPage />],
  ["production", "production.read", <ProductionPage />],
  ["production/:id", "production.read", <ProductionDetailPage />],
  ["hr", "hr.read", <HrPage />],
  ["recruitment", "recruit.manage", <RecruitmentPage />],
  ["recruitment/:id", "recruit.manage", <JobPostingPage />],
  ["sustainability", "energy.read", <SustainabilityPage />],
  ["admin/users", "users.manage", <UsersPage />],
  ["admin/audit", "audit.read", <AuditPage />],
  ["admin/permissions", "users.manage", <PermissionsPage />],
];

export function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/" element={<Protected />}>
        <Route index element={<DashboardPage />} />
        <Route path="my-leave" element={<MyLeavePage />} />
        <Route path="assistant" element={<AssistantPage />} />
        <Route path="purchase-requests" element={<PurchaseRequestsPage />} />
        <Route path="account/security" element={<SecurityPage />} />
        {guarded.map(([path, permission, element]) => (
          <Route key={path} path={path} element={<Guard permission={permission}>{element}</Guard>} />
        ))}
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  );
}
