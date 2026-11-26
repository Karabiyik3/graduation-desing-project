import { useState } from "react";
import { Button } from "@/components/ui/button";
import {
    allowed,
    choices,
    CommandForm,
    Field,
    Issue,
    num,
    Records,
    Rows,
    useOptions,
    useRead,
    val,
    type Profile,
    type Row,
} from "./shared";

export function Leave() {
    const year = new Date().getFullYear();
    const q = useRead<{ remaining: number; allowance: number }>("/me/leave-context?year=" + year);
    return (
        <>
            {q.error && <Issue error={q.error} />}
            {q.data && (
                <p>
                    {year} leave allowance · {q.data.allowance} working days · Remaining {q.data.remaining} working days
                </p>
            )}
            <CommandForm
                title="Leave request"
                button="Submit request"
                command={(f) => ({
                    path: "/me/leave-requests",
                    data: { startDate: val(f, "from"), endDate: val(f, "to"), category: val(f, "category") },
                })}
            >
                <Field name="from" label="Start" type="date" />
                <Field name="to" label="End" type="date" />
                <Field name="category" label="Leave type" />
            </CommandForm>
            <Records
                title="My requests"
                path="/me/leave-requests"
                columns={["startDate", "endDate", "category", "workingDays", "status"]}
            />
        </>
    );
}
export function Hr() {
    const [leave, setLeave] = useState<Row | null>(null),
        [employee, setEmployee] = useState<Row | null>(null);
    const employees = useOptions("/employees");
    return (
        <>
            <Records
                title="Leave requests"
                path="/leave-requests"
                columns={["employeeId", "startDate", "endDate", "category", "workingDays", "status"]}
                cell={(k, r) =>
                    k === "employeeId" ? employees.data?.find((e) => e.id === r.employeeId)?.name : undefined
                }
                action={(r) =>
                    r.status === "Pending" && (
                        <Button variant="outline" onClick={() => setLeave(r)}>
                            Review
                        </Button>
                    )
                }
            />
            {leave && (
                <CommandForm
                    key={String(leave.id)}
                    title="Leave decision"
                    onSaved={() => setLeave(null)}
                    command={(f) => ({
                        path: `/leave-requests/${leave.id}/decision`,
                        data: {
                            expectedVersion: leave.version,
                            approve: val(f, "decision") === "yes",
                            reason: val(f, "reason"),
                        },
                    })}
                >
                    <Field
                        name="decision"
                        label="Decision"
                        options={[
                            { value: "yes", label: "Approve" },
                            { value: "no", label: "Reject" },
                        ]}
                    />
                    <Field name="reason" label="Reason" />
                </CommandForm>
            )}
            {employees.error && <Issue error={employees.error} />}
            <Records
                title="Employee"
                path="/employees"
                columns={["code", "name", "leaveAllowance", "active"]}
                action={(r) =>
                    r.active && (
                        <Button variant="outline" onClick={() => setEmployee(r)}>
                            Time and payroll
                        </Button>
                    )
                }
            />
            {employee && (
                <section key={String(employee.id)} className="space-y-3">
                    <h2>{employee.name}</h2>
                    <CommandForm
                        title="Enter reviewed time"
                        command={(f) => ({
                            path: "/time-entries",
                            data: {
                                employeeId: employee.id,
                                day: val(f, "day"),
                                kind: val(f, "kind"),
                                hours: num(f, "hours"),
                                overtimeRate: num(f, "rate"),
                                reviewed: true,
                            },
                        })}
                    >
                        <Field name="day" label="Day" type="date" />
                        <Field
                            name="kind"
                            label="Time type"
                            options={[
                                { value: "Normal", label: "Normal" },
                                { value: "Overtime", label: "Overtime" },
                            ]}
                        />
                        <Field name="hours" label="Hours" type="number" min={0} max={24} step="any" />
                        <Field
                            name="rate"
                            label="Overtime hourly rate"
                            type="number"
                            min={0}
                            step="any"
                            initial={0}
                        />
                    </CommandForm>
                    <CommandForm
                        title="Calculate demo payroll"
                        command={(f) => ({
                            path: "/payroll-drafts",
                            data: {
                                employeeId: employee.id,
                                expectedEmployeeVersion: employee.version,
                                period: val(f, "period"),
                                demoDeductions: num(f, "deductions"),
                            },
                        })}
                    >
                        <Field name="period" label="Period" type="month" />
                        <Field
                            name="deductions"
                            label="Demo deductions"
                            type="number"
                            min={0}
                            initial={0}
                            step="any"
                        />
                    </CommandForm>
                    <Records
                        title="Payroll drafts"
                        path={"/payroll-drafts?employeeId=" + employee.id}
                        columns={["period", "revision", "gross", "net"]}
                    />
                </section>
            )}
        </>
    );
}
export function Production() {
    const products = useOptions("/products"),
        warehouses = useOptions("/warehouses");
    const [recipe, setRecipe] = useState<Row | null>(null),
        [batch, setBatch] = useState<Row | null>(null);
    const requirements = useRead<Row[]>(
        `/production/requirements?recipeId=${batch?.bomId}&warehouseId=${batch?.warehouseId}&quantity=${batch?.planned}`,
        !!batch,
    );
    const productName = (k: string, r: Row) =>
        k === "productId" ? products.data?.find((o) => o.id === r.productId)?.name : undefined;
    return (
        <>
            {(products.error || warehouses.error || requirements.error) && (
                <Issue error={(products.error || warehouses.error || requirements.error)!} />
            )}
            <CommandForm
                title="Create recipe"
                command={(f) => ({
                    path: "/recipes",
                    data: {
                        productId: val(f, "product"),
                        version: val(f, "version"),
                        laborPerUnit: num(f, "labor"),
                        overheadPerUnit: num(f, "overhead"),
                        components: [{ productId: val(f, "component"), quantityPerUnit: num(f, "quantity") }],
                    },
                })}
            >
                <Field name="product" label="Output product" options={choices(products.data)} />
                <Field name="version" label="Recipe version" />
                <Field name="component" label="Component" options={choices(products.data)} />
                <Field name="quantity" label="Consumption per unit" type="number" min={0.0001} step="any" />
                <Field name="labor" label="Labor per unit" type="number" min={0} initial={0} step="any" />
                <Field name="overhead" label="Overhead per unit" type="number" min={0} initial={0} step="any" />
            </CommandForm>
            <Records
                title="Recipes"
                path="/recipes"
                columns={["productId", "recipeVersion", "laborPerUnit", "overheadPerUnit"]}
                cell={productName}
                action={(r) =>
                    r.active && (
                        <Button variant="outline" onClick={() => setRecipe(r)}>
                            Plan
                        </Button>
                    )
                }
            />
            {recipe && (
                <CommandForm
                    key={String(recipe.id)}
                    title={"Production plan · " + recipe.recipeVersion}
                    onSaved={() => setRecipe(null)}
                    command={(f) => ({
                        path: "/production-orders",
                        data: {
                            number: val(f, "number"),
                            recipeId: recipe.id,
                            warehouseId: val(f, "warehouse"),
                            quantity: num(f, "quantity"),
                        },
                    })}
                >
                    <Field name="number" label="Order number" />
                    <Field name="warehouse" label="Warehouse" options={choices(warehouses.data)} />
                    <Field name="quantity" label="Planned quantity" type="number" min={0.0001} step="any" />
                </CommandForm>
            )}
            <Records
                title="Production orders"
                path="/production-orders"
                columns={["number", "planned", "accepted", "rejected", "status", "totalCost"]}
                action={(r) =>
                    r.status === "Planned" && (
                        <Button variant="outline" onClick={() => setBatch(r)}>
                            Materials and completion
                        </Button>
                    )
                }
            />
            {batch && requirements.data && (
                <section className="space-y-3">
                    <Rows
                        rows={requirements.data}
                        columns={["productId", "required", "available", "shortage", "plannedCost"]}
                        cell={productName}
                    />
                    <CommandForm
                        key={String(batch.id)}
                        title={"Complete batch · " + batch.number}
                        onSaved={() => setBatch(null)}
                        command={(f) => ({
                            path: `/production-orders/${batch.id}/completion`,
                            data: {
                                expectedVersion: batch.version,
                                accepted: num(f, "accepted"),
                                rejected: num(f, "rejected"),
                                consumption: requirements.data.map((r) => ({
                                    productId: r.productId,
                                    quantity: num(f, String(r.productId)),
                                })),
                            },
                        })}
                    >
                        <Field
                            name="accepted"
                            label="Accepted"
                            type="number"
                            min={0.0001}
                            step="any"
                            initial={Number(batch.planned)}
                        />
                        <Field name="rejected" label="Scrap" type="number" min={0} initial={0} step="any" />
                        {requirements.data.map((r) => (
                            <Field
                                key={String(r.productId)}
                                label={"Actual consumption · " + (productName("productId", r) ?? r.productId)}
                                name={String(r.productId)}
                                type="number"
                                min={0}
                                step="any"
                                initial={Number(r.required)}
                            />
                        ))}
                    </CommandForm>
                </section>
            )}
        </>
    );
}
export function Energy({ person }: { person: Profile }) {
    const [scope, setScope] = useState<{ key: string; id: string; label: string } | null>(null);
    const year = new Date().getFullYear();
    const q = useRead<Row[]>(
        `/sustainability/indicators?from=${year}-01-01T00:00:00Z&to=${year + 1}-01-01T00:00:00Z` +
            (scope ? `&${scope.key}=${scope.id}` : ""),
        !!scope || allowed(person, "energy.read"),
    );
    return (
        <>
            {allowed(person, "energy.warehouse") && (
                <Records
                    title="Warehouse energy scope"
                    path="/warehouses"
                    columns={["code", "name"]}
                    action={(r) => (
                        <Button
                            variant="outline"
                            onClick={() => setScope({ key: "warehouseId", id: String(r.id), label: String(r.name) })}
                        >
                            Select warehouse
                        </Button>
                    )}
                />
            )}
            {allowed(person, "energy.batch") && (
                <Records
                    title="Production energy scope"
                    path="/production-orders"
                    columns={["number", "status"]}
                    action={(r) => (
                        <Button
                            variant="outline"
                            onClick={() =>
                                setScope({ key: "productionOrderId", id: String(r.id), label: String(r.number) })
                            }
                        >
                            Select order
                        </Button>
                    )}
                />
            )}
            {scope && (
                <CommandForm
                    key={scope.id}
                    title={scope.label + " · Energy record"}
                    command={(f) => {
                        const fuel = val(f, "carrier") === "Fuel",
                            quantity = num(f, "quantity");
                        return {
                            path: "/energy/observations",
                            data: {
                                carrier: fuel ? "Fuel" : "Electricity",
                                unit: fuel ? "L" : "kWh",
                                startAt: new Date(val(f, "from")).toISOString(),
                                endAt: new Date(val(f, "to")).toISOString(),
                                evidenceStatus: val(f, "evidence"),
                                quantity,
                                sourceKey: val(f, "key"),
                                sourceMetadata: val(f, "source"),
                                allocations: [{ [scope.key]: scope.id, quantity, basis: val(f, "source") }],
                            },
                        };
                    }}
                >
                    <Field name="key" label="Source code" />
                    <Field name="source" label="Measurement source" />
                    <Field
                        name="carrier"
                        label="Energy"
                        options={[
                            { value: "Electricity", label: "Electricity (kWh)" },
                            { value: "Fuel", label: "Fuel (L)" },
                        ]}
                    />
                    <Field name="from" label="Start" type="datetime-local" />
                    <Field name="to" label="End" type="datetime-local" />
                    <Field name="quantity" label="Quantity" type="number" min={0} step="any" />
                    <Field
                        name="evidence"
                        label="Data type"
                        options={[
                            { value: "Measured", label: "Measured" },
                            { value: "Estimated", label: "Estimated" },
                        ]}
                    />
                </CommandForm>
            )}
            {q.error && <Issue error={q.error} />}
            {q.data && (
                <section>
                    <h2 className="mb-2 font-medium">
                        {year} indicators · {scope?.label ?? "General"}
                    </h2>
                    <Rows rows={q.data} columns={["carrier", "unit", "quantity", "knownSources", "unknownSources"]} />
                </section>
            )}
            <Records
                title="Conversion factors"
                path="/energy/factors"
                columns={["carrier", "fromUnit", "toUnit", "factor", "source"]}
            />
        </>
    );
}
