import { useState } from "react";
import { Button } from "@/components/ui/button";
import {
    allowed,
    choices,
    CommandForm,
    Field,
    inputStyle,
    Issue,
    num,
    Records,
    Rows,
    show,
    useOptions,
    useRead,
    val,
    type Profile,
    type Row,
} from "./shared";

export function Catalog({ person }: { person: Profile }) {
    const edit = allowed(person, "inventory.master");
    return (
        <>
            {edit && (
                <CommandForm
                    title="Add product"
                    command={(f) => ({
                        path: "/products",
                        data: {
                            code: val(f, "code"),
                            name: val(f, "name"),
                            unit: val(f, "unit"),
                            reorderLevel: num(f, "level"),
                        },
                    })}
                >
                    <Field name="code" label="Product code" />
                    <Field name="name" label="Product name" />
                    <Field name="unit" label="Unit" initial="pcs" />
                    <Field name="level" label="Reorder level" type="number" step="any" min={0} initial={0} />
                </CommandForm>
            )}
            <Records title="Products" path="/products" columns={["code", "name", "unit", "reorderLevel", "active"]} />
            {edit && (
                <CommandForm
                    title="Add warehouse"
                    command={(f) => ({ path: "/warehouses", data: { code: val(f, "code"), name: val(f, "name") } })}
                >
                    <Field name="code" label="Warehouse code" />
                    <Field name="name" label="Warehouse name" />
                </CommandForm>
            )}
            <Records title="Warehouses" path="/warehouses" columns={["code", "name", "active"]} />
        </>
    );
}
export function Inventory({ person }: { person: Profile }) {
    const products = useOptions("/products"),
        warehouses = useOptions("/warehouses");
    const [kind, setKind] = useState("In");
    const cell = (k: string, r: Row) =>
        (k === "productId" ? products.data : k === "warehouseId" ? warehouses.data : undefined)?.find(
            (o) => o.id === r[k],
        )?.name;
    return (
        <>
            {(products.error || warehouses.error) && <Issue error={(products.error || warehouses.error)!} />}
            <Records
                title="Warehouse balances"
                path="/inventory"
                columns={["productId", "warehouseId", "quantity", "averageCost", "inventoryValue"]}
                cell={cell}
            />
            {allowed(person, "inventory.move") && (
                <CommandForm
                    title="Stock movement"
                    command={(f) => ({
                        path: "/stock-movements",
                        data: {
                            kind,
                            warehouseId: val(f, "warehouse"),
                            targetWarehouseId: kind === "Transfer" ? val(f, "target") : null,
                            reason: val(f, "reason"),
                            lines: [
                                {
                                    productId: val(f, "product"),
                                    quantity: num(f, "quantity"),
                                    unitCost: kind === "In" ? num(f, "cost") : 0,
                                },
                            ],
                        },
                    })}
                >
                    <label className="grid gap-1 text-sm">
                        Movement type
                        <select className={inputStyle} value={kind} onChange={(e) => setKind(e.target.value)}>
                            <option value="In">In</option>
                            <option value="Out">Out</option>
                            <option value="Transfer">Transfer</option>
                        </select>
                    </label>
                    <Field name="product" label="Product" options={choices(products.data)} />
                    <Field name="warehouse" label="Warehouse" options={choices(warehouses.data)} />
                    {kind === "Transfer" && (
                        <Field name="target" label="Target warehouse" options={choices(warehouses.data)} />
                    )}
                    <Field name="quantity" label="Quantity" type="number" min={0.0001} step="any" />
                    {kind === "In" && <Field name="cost" label="Unit cost" type="number" min={0} step="any" />}
                    <Field name="reason" label="Description" />
                </CommandForm>
            )}
            <Records
                title="Stock movements"
                path="/stock-movements"
                columns={["createdAt", "productId", "warehouseId", "signedQuantity", "signedValue"]}
                cell={cell}
            />
        </>
    );
}
export function Partners({ person }: { person: Profile }) {
    const kinds = [];
    if (allowed(person, "commerce.purchase")) kinds.push({ value: "Supplier", label: "Supplier" });
    if (allowed(person, "commerce.sales")) kinds.push({ value: "Customer", label: "Customer" });
    return (
        <>
            {!!kinds.length && (
                <CommandForm
                    title="Add partner"
                    command={(f) => ({
                        path: "/partners",
                        data: {
                            kind: val(f, "kind"),
                            code: val(f, "code"),
                            name: val(f, "name"),
                            contact: val(f, "contact"),
                        },
                    })}
                >
                    <Field name="kind" label="Type" options={kinds} initial={kinds[0].value} />
                    <Field name="code" label="Code" />
                    <Field name="name" label="Name" />
                    <Field name="contact" label="Contact (optional)" required={false} />
                </CommandForm>
            )}
            <Records title="Partners" path="/partners" columns={["code", "name", "kind", "active"]} />
        </>
    );
}
function OrderForm({ purchase }: { purchase: boolean }) {
    const products = useOptions("/products"),
        partners = useOptions("/partners");
    const [lines, setLines] = useState([0]);
    return (
        <>
            {(products.error || partners.error) && <Issue error={(products.error || partners.error)!} />}
            <CommandForm
                title={purchase ? "Create purchase draft" : "Create sales order"}
                onSaved={() => setLines([0])}
                command={(f) => ({
                    path: "/orders",
                    data: {
                        number: val(f, "number"),
                        kind: purchase ? "Purchase" : "Sales",
                        partnerId: val(f, "partner"),
                        lines: lines.map((id) => ({
                            productId: val(f, "product" + id),
                            quantity: num(f, "qty" + id),
                            unitPrice: num(f, "price" + id),
                            demoTaxRate: num(f, "tax" + id) / 100,
                        })),
                    },
                })}
            >
                <Field name="number" label="Order number" />
                <Field
                    name="partner"
                    label={purchase ? "Supplier" : "Customer"}
                    options={choices(partners.data, purchase ? "Supplier" : "Customer")}
                />
                {lines.map((id, i) => (
                    <div key={id} className="col-span-full grid gap-2 rounded border p-3 sm:grid-cols-4">
                        <Field name={"product" + id} label="Product" options={choices(products.data)} />
                        <Field name={"qty" + id} label="Quantity" type="number" min={0.0001} step="any" />
                        <Field name={"price" + id} label="Unit price" type="number" min={0} step="any" />
                        <Field
                            name={"tax" + id}
                            label="Demo tax (%)"
                            type="number"
                            min={0}
                            max={100}
                            step="any"
                            initial={0}
                        />
                        {i > 0 && (
                            <Button variant="ghost" onClick={() => setLines(lines.filter((l) => l !== id))}>
                                Remove line
                            </Button>
                        )}
                    </div>
                ))}
                <Button variant="outline" onClick={() => setLines([...lines, lines[lines.length - 1] + 1])}>
                    Add line
                </Button>
            </CommandForm>
        </>
    );
}
export function Orders({ person, purchase }: { person: Profile; purchase: boolean }) {
    const [selected, setSelected] = useState<Row | null>(null);
    const own = allowed(person, purchase ? "commerce.purchase" : "commerce.sales");
    const path = "/orders?kind=" + (purchase ? "Purchase" : "Sales");
    const detail = useRead<{ lines: Row[] }>("/orders/" + selected?.id, !!selected && own);
    const products = useOptions("/products");
    return (
        <>
            {(own || (purchase && allowed(person, "commerce.purchase-draft"))) && <OrderForm purchase={purchase} />}
            <Records
                title="Orders"
                path={path}
                columns={["number", "status", "net", "tax"]}
                action={(r) => (
                    <Button variant="outline" onClick={() => setSelected(r)}>
                        Select
                    </Button>
                )}
            />
            {selected && (
                <section className="space-y-3 rounded-lg border p-4" key={String(selected.id) + selected.version}>
                    <h2 className="font-medium">
                        {selected.number} · {show(selected.status)}
                    </h2>
                    {own &&
                        (detail.error ? (
                            <Issue error={detail.error} />
                        ) : (
                            detail.data && (
                                <Rows
                                    rows={detail.data.lines}
                                    columns={["productId", "quantity", "unitPrice", "fulfilled"]}
                                    cell={(k, r) =>
                                        k === "productId"
                                            ? products.data?.find((p) => p.id === r.productId)?.name
                                            : undefined
                                    }
                                />
                            )
                        ))}
                    {purchase && own && selected.status === "Draft" && (
                        <CommandForm
                            title="Purchase approval"
                            button="Submit for approval"
                            onSaved={() => setSelected(null)}
                            command={() => ({
                                path: `/purchase-orders/${selected.id}/submit`,
                                data: { expectedVersion: selected.version },
                            })}
                        />
                    )}
                    {purchase && allowed(person, "commerce.approve") && selected.status === "PendingApproval" && (
                        <CommandForm
                            title="Manager decision"
                            button="Save decision"
                            onSaved={() => setSelected(null)}
                            command={(f) => ({
                                path: `/purchase-orders/${selected.id}/decision`,
                                data: {
                                    expectedVersion: selected.version,
                                    approve: val(f, "decision") === "approve",
                                    reason: val(f, "reason"),
                                },
                            })}
                        >
                            <Field
                                name="decision"
                                label="Decision"
                                options={[
                                    { value: "approve", label: "Approve" },
                                    { value: "reject", label: "Reject" },
                                ]}
                            />
                            <Field name="reason" label="Reason" />
                        </CommandForm>
                    )}
                </section>
            )}
        </>
    );
}
export function Fulfilment() {
    const [id, setId] = useState("");
    const detail = useRead<{
        number: string;
        id: string;
        version: number;
        kind: string;
        status: string;
        lines: { id: string; productId: string; quantity: number; fulfilled: number }[];
    }>("/fulfilment/orders/" + id, !!id);
    const products = useOptions("/products"),
        warehouses = useOptions("/warehouses");
    const order = detail.data;
    return (
        <>
            <Records
                title="Delivery and receipt orders"
                path="/fulfilment/orders"
                columns={["number", "kind", "status"]}
                action={(r) =>
                    (r.status === "Approved" || r.status === "Confirmed") && (
                        <Button variant="outline" onClick={() => setId(String(r.id))}>
                            Process
                        </Button>
                    )
                }
            />
            {(detail.error || products.error || warehouses.error) && (
                <Issue error={(detail.error || products.error || warehouses.error)!} />
            )}
            {id && order && (
                <CommandForm
                    key={order.id + order.version}
                    title={order.number + " · " + (order.kind === "Purchase" ? "Goods receipt" : "Delivery")}
                    onSaved={() => setId("")}
                    button={order.kind === "Purchase" ? "Save goods receipt" : "Save delivery"}
                    command={(f) => {
                        const lines = order.lines
                            .map((l) => ({ orderLineId: l.id, quantity: num(f, l.id) }))
                            .filter((l) => l.quantity > 0);
                        if (!lines.length) throw new Error("Enter a quantity for at least one line.");
                        return {
                            path:
                                order.kind === "Purchase"
                                    ? `/purchase-orders/${order.id}/receipts`
                                    : `/sales-orders/${order.id}/deliveries`,
                            data: { expectedVersion: order.version, warehouseId: val(f, "warehouse"), lines },
                        };
                    }}
                >
                    <Field name="warehouse" label="Warehouse" options={choices(warehouses.data)} />
                    {order.lines
                        .filter((l) => l.quantity > l.fulfilled)
                        .map((l) => (
                            <Field
                                key={l.id}
                                name={l.id}
                                label={
                                    (products.data?.find((p) => p.id === l.productId)?.name ?? l.productId) +
                                    " · Quantity"
                                }
                                type="number"
                                min={0}
                                step="any"
                                max={l.quantity - l.fulfilled}
                                initial={l.quantity - l.fulfilled}
                            />
                        ))}
                </CommandForm>
            )}
        </>
    );
}
