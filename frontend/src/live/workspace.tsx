import { useState, type ReactElement } from "react";
import { Navigate, Route, Routes } from "react-router-dom";
import { QueryClient, QueryClientProvider, useQueryClient } from "@tanstack/react-query";
import { PackageCheck } from "lucide-react";
import { useAuth } from "@/hooks/use-auth";
import { NAV_GROUPS } from "@/lib/nav";
import { AppLayout } from "@/components/layout/app-layout";
import { Button } from "@/components/ui/button";
import { PageHeader } from "@/components/ui/kit";
import { ForbiddenPage, NotFoundPage } from "@/pages/not-found";
import { Catalog, Fulfilment, Inventory, Orders, Partners } from "./operations";
import { Invoices, Journals, Payments } from "./finance";
import { Energy, Hr, Leave, Production } from "./people-production";
import { allowed, Issue, Records, useRead, type Profile } from "./shared";
import { AssistantScreen } from "./assistant";

const metrics: Record<string, string> = {
    products: "Active products",
    warehouses: "Active warehouses",
    pendingPurchases: "Purchases pending approval",
    openSales: "Open sales",
    invoiceCount: "Invoices",
    invoiced: "Invoiced amount",
    paymentCount: "Payments",
    plannedBatches: "Planned batches",
    completedBatches: "Completed batches",
    activeEmployees: "Active employees",
    pendingLeave: "Pending leave",
};
function Dashboard({ person }: { person: Profile }) {
    const q = useRead<{ summaries: Record<string, Record<string, number>>; queriedAtUtc: string }>("/dashboard");
    if (q.error) return <Issue error={q.error} />;
    if (!q.data) return <p>Loading summaries…</p>;
    return (
        <>
            <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
                {Object.values(q.data.summaries)
                    .flatMap((s) => Object.entries(s))
                    .map(([k, n]) => (
                        <div key={k} className="rounded-lg border bg-card p-4">
                            <p className="text-sm text-muted-foreground">{metrics[k] ?? k}</p>
                            <p className="mt-1 text-2xl font-semibold">{n.toLocaleString("en-GB")}</p>
                        </div>
                    ))}
            </div>
            {person.employeeId && allowed(person, "hr.own") && (
                <Records
                    title="My recent leave requests"
                    path="/me/leave-requests"
                    columns={["startDate", "endDate", "category", "status"]}
                />
            )}
        </>
    );
}

function Workspace() {
    const { signOut } = useAuth();
    const cache = useQueryClient();
    const me = useRead<Profile>("/me");
    if (me.error)
        return (
            <main className="mx-auto max-w-xl space-y-4 p-6">
                <h1 className="text-xl font-medium">Could not open the ERP session</h1>
                <Issue error={me.error} />
                <Button onClick={() => void me.refetch()}>Try again</Button>{" "}
                <Button variant="outline" onClick={() => void signOut()}>
                    Sign out
                </Button>
            </main>
        );
    if (!me.data) return <p className="p-6">Loading ERP permissions…</p>;
    const p = me.data;
    const pages: Record<string, { visible: boolean; screen: ReactElement }> = {
        "/": { visible: true, screen: <Dashboard person={p} /> },
        "/my-leave": { visible: !!p.employeeId && allowed(p, "hr.own"), screen: <Leave /> },
        "/assistant": { visible: true, screen: <AssistantScreen person={p} /> },
        "/sales": {
            visible: allowed(p, "commerce.sales", "commerce.summary"),
            screen: <Orders key="sales" person={p} purchase={false} />,
        },
        "/purchasing": {
            visible: allowed(p, "commerce.purchase", "commerce.summary"),
            screen: <Orders key="purchase" person={p} purchase />,
        },
        "/partners": {
            visible: allowed(p, "commerce.purchase", "commerce.sales", "commerce.purchase-draft"),
            screen: <Partners person={p} />,
        },
        "/catalog": { visible: allowed(p, "inventory.master", "inventory.read"), screen: <Catalog person={p} /> },
        "/inventory": { visible: allowed(p, "inventory.read"), screen: <Inventory person={p} /> },
        "/fulfilment": { visible: allowed(p, "commerce.receive", "commerce.deliver"), screen: <Fulfilment /> },
        "/invoices": { visible: allowed(p, "finance.detail"), screen: <Invoices /> },
        "/payments": { visible: allowed(p, "finance.detail"), screen: <Payments /> },
        "/accounting": { visible: allowed(p, "finance.detail"), screen: <Journals /> },
        "/production": { visible: allowed(p, "production.manage", "production.detail"), screen: <Production /> },
        "/hr": { visible: allowed(p, "hr.manage"), screen: <Hr /> },
        "/sustainability": {
            visible: allowed(p, "energy.batch", "energy.warehouse", "energy.read"),
            screen: <Energy person={p} />,
        },
        "/admin/users": {
            visible: allowed(p, "users.manage"),
            screen: <Records title="ERP users" path="/users" columns={["displayName", "active", "version"]} />,
        },
        "/admin/audit": {
            visible: allowed(p, "audit.read"),
            screen: (
                <Records title="Audit log" path="/audit" columns={["occurredAt", "operation", "outcome"]} />
            ),
        },
    };
    const groups = NAV_GROUPS.map((g) => ({ ...g, items: g.items.filter((i) => pages[i.to]?.visible) }));
    if (pages["/fulfilment"].visible)
        groups
            .find((g) => g.label === "Stock")
            ?.items.push({ to: "/fulfilment", label: "Goods receipt & delivery", icon: PackageCheck });
    return (
        <AppLayout live={{ groups, name: p.displayName, roles: p.roles }}>
            <Routes>
                {Object.entries(pages).map(([path, page]) => (
                    <Route
                        key={path}
                        path={path}
                        element={
                            page.visible ? (
                                <div className="space-y-4">
                                    <PageHeader
                                        title={groups.flatMap((g) => g.items).find((i) => i.to === path)?.label}
                                        actions={
                                            <Button variant="outline" onClick={() => void cache.invalidateQueries()}>
                                                Refresh
                                            </Button>
                                        }
                                    />
                                    {page.screen}
                                </div>
                            ) : (
                                <ForbiddenPage />
                            )
                        }
                    />
                ))}
                <Route path="*" element={<NotFoundPage />} />
            </Routes>
        </AppLayout>
    );
}
function SessionWorkspace() {
    const [client] = useState(() => new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 0 } } }));
    return (
        <QueryClientProvider client={client}>
            <Workspace />
        </QueryClientProvider>
    );
}
export function LiveEntry() {
    const { loading, liveEmail } = useAuth();
    if (loading) return <p className="p-6">Loading session…</p>;
    return liveEmail ? <SessionWorkspace key={liveEmail} /> : <Navigate to="/login" replace />;
}
