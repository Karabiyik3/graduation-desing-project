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
                    {year} izin hakkı · {q.data.allowance} iş günü · Kalan {q.data.remaining} iş günü
                </p>
            )}
            <CommandForm
                title="İzin talebi"
                button="Talep gönder"
                command={(f) => ({
                    path: "/me/leave-requests",
                    data: { startDate: val(f, "from"), endDate: val(f, "to"), category: val(f, "category") },
                })}
            >
                <Field name="from" label="Başlangıç" type="date" />
                <Field name="to" label="Bitiş" type="date" />
                <Field name="category" label="İzin türü" />
            </CommandForm>
            <Records
                title="Taleplerim"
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
                title="İzin talepleri"
                path="/leave-requests"
                columns={["employeeId", "startDate", "endDate", "category", "workingDays", "status"]}
                cell={(k, r) =>
                    k === "employeeId" ? employees.data?.find((e) => e.id === r.employeeId)?.name : undefined
                }
                action={(r) =>
                    r.status === "Pending" && (
                        <Button variant="outline" onClick={() => setLeave(r)}>
                            Değerlendir
                        </Button>
                    )
                }
            />
            {leave && (
                <CommandForm
                    key={String(leave.id)}
                    title="İzin kararı"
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
                        label="Karar"
                        options={[
                            { value: "yes", label: "Onayla" },
                            { value: "no", label: "Reddet" },
                        ]}
                    />
                    <Field name="reason" label="Gerekçe" />
                </CommandForm>
            )}
            {employees.error && <Issue error={employees.error} />}
            <Records
                title="Personel"
                path="/employees"
                columns={["code", "name", "leaveAllowance", "active"]}
                action={(r) =>
                    r.active && (
                        <Button variant="outline" onClick={() => setEmployee(r)}>
                            Mesai ve bordro
                        </Button>
                    )
                }
            />
            {employee && (
                <section key={String(employee.id)} className="space-y-3">
                    <h2>{employee.name}</h2>
                    <CommandForm
                        title="İncelenmiş mesai gir"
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
                        <Field name="day" label="Gün" type="date" />
                        <Field
                            name="kind"
                            label="Mesai türü"
                            options={[
                                { value: "Normal", label: "Normal" },
                                { value: "Overtime", label: "Fazla mesai" },
                            ]}
                        />
                        <Field name="hours" label="Saat" type="number" min={0} max={24} step="any" />
                        <Field
                            name="rate"
                            label="Fazla mesai saat ücreti"
                            type="number"
                            min={0}
                            step="any"
                            initial={0}
                        />
                    </CommandForm>
                    <CommandForm
                        title="Örnek bordro hesapla"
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
                        <Field name="period" label="Dönem" type="month" />
                        <Field
                            name="deductions"
                            label="Örnek kesintiler"
                            type="number"
                            min={0}
                            initial={0}
                            step="any"
                        />
                    </CommandForm>
                    <Records
                        title="Bordro taslakları"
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
                title="Reçete oluştur"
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
                <Field name="product" label="Çıktı ürünü" options={choices(products.data)} />
                <Field name="version" label="Reçete sürümü" />
                <Field name="component" label="Bileşen" options={choices(products.data)} />
                <Field name="quantity" label="Birim başına tüketim" type="number" min={0.0001} step="any" />
                <Field name="labor" label="Birim işçilik" type="number" min={0} initial={0} step="any" />
                <Field name="overhead" label="Birim genel gider" type="number" min={0} initial={0} step="any" />
            </CommandForm>
            <Records
                title="Reçeteler"
                path="/recipes"
                columns={["productId", "recipeVersion", "laborPerUnit", "overheadPerUnit"]}
                cell={productName}
                action={(r) =>
                    r.active && (
                        <Button variant="outline" onClick={() => setRecipe(r)}>
                            Planla
                        </Button>
                    )
                }
            />
            {recipe && (
                <CommandForm
                    key={String(recipe.id)}
                    title={"Üretim planı · " + recipe.recipeVersion}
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
                    <Field name="number" label="Emir numarası" />
                    <Field name="warehouse" label="Depo" options={choices(warehouses.data)} />
                    <Field name="quantity" label="Planlanan miktar" type="number" min={0.0001} step="any" />
                </CommandForm>
            )}
            <Records
                title="Üretim emirleri"
                path="/production-orders"
                columns={["number", "planned", "accepted", "rejected", "status", "totalCost"]}
                action={(r) =>
                    r.status === "Planned" && (
                        <Button variant="outline" onClick={() => setBatch(r)}>
                            Malzeme ve tamamlama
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
                        title={"Partiyi tamamla · " + batch.number}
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
                            label="Kabul"
                            type="number"
                            min={0.0001}
                            step="any"
                            initial={Number(batch.planned)}
                        />
                        <Field name="rejected" label="Fire" type="number" min={0} initial={0} step="any" />
                        {requirements.data.map((r) => (
                            <Field
                                key={String(r.productId)}
                                label={"Gerçek tüketim · " + (productName("productId", r) ?? r.productId)}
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
                    title="Depo enerji kapsamı"
                    path="/warehouses"
                    columns={["code", "name"]}
                    action={(r) => (
                        <Button
                            variant="outline"
                            onClick={() => setScope({ key: "warehouseId", id: String(r.id), label: String(r.name) })}
                        >
                            Depoyu seç
                        </Button>
                    )}
                />
            )}
            {allowed(person, "energy.batch") && (
                <Records
                    title="Üretim enerji kapsamı"
                    path="/production-orders"
                    columns={["number", "status"]}
                    action={(r) => (
                        <Button
                            variant="outline"
                            onClick={() =>
                                setScope({ key: "productionOrderId", id: String(r.id), label: String(r.number) })
                            }
                        >
                            Emri seç
                        </Button>
                    )}
                />
            )}
            {scope && (
                <CommandForm
                    key={scope.id}
                    title={scope.label + " · Enerji kaydı"}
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
                    <Field name="key" label="Kaynak kodu" />
                    <Field name="source" label="Ölçüm kaynağı" />
                    <Field
                        name="carrier"
                        label="Enerji"
                        options={[
                            { value: "Electricity", label: "Elektrik (kWh)" },
                            { value: "Fuel", label: "Yakıt (L)" },
                        ]}
                    />
                    <Field name="from" label="Başlangıç" type="datetime-local" />
                    <Field name="to" label="Bitiş" type="datetime-local" />
                    <Field name="quantity" label="Miktar" type="number" min={0} step="any" />
                    <Field
                        name="evidence"
                        label="Veri türü"
                        options={[
                            { value: "Measured", label: "Ölçülen" },
                            { value: "Estimated", label: "Tahmini" },
                        ]}
                    />
                </CommandForm>
            )}
            {q.error && <Issue error={q.error} />}
            {q.data && (
                <section>
                    <h2 className="mb-2 font-medium">
                        {year} göstergeleri · {scope?.label ?? "Genel"}
                    </h2>
                    <Rows rows={q.data} columns={["carrier", "unit", "quantity", "knownSources", "unknownSources"]} />
                </section>
            )}
            <Records
                title="Dönüşüm katsayıları"
                path="/energy/factors"
                columns={["carrier", "fromUnit", "toUnit", "factor", "source"]}
            />
        </>
    );
}
