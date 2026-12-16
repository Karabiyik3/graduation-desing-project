import { useState, type FormEvent } from "react";
import { Link, useNavigate } from "react-router-dom";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { FormDialog, Modal, ModalFooter } from "@/components/ui/dialogs";
import { Input, Select } from "@/components/ui/input";
import { ErrorNote, PageHeader, StatusBadge, useSubmit } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import { lastPurchase } from "@/data/reports";
import { productName } from "@/data/selectors";
import { createPurchaseRequest, orderPurchaseRequests, rejectPurchaseRequest, useDb } from "@/data/store";
import type { PurchaseRequest } from "@/data/types";
import { useActor } from "@/hooks/use-auth";
import { date, qty } from "@/lib/format";

function OrderDialog({ requests, onClose }: { requests: PurchaseRequest[]; onClose: () => void }) {
  const db = useDb();
  const navigate = useNavigate();
  const suppliers = db.partners.filter((p) => p.kind === "Supplier" && p.active);
  const productIds = [...new Set(requests.map((r) => r.productId))];
  const last = Object.fromEntries(productIds.map((id) => [id, lastPurchase(db, id)]));
  const [supplierId, setSupplierId] = useState(last[productIds[0]]?.partnerId ?? suppliers[0]?.id ?? "");
  const [prices, setPrices] = useState<Record<string, string>>(Object.fromEntries(productIds.map((id) => [id, last[id] ? String(last[id]!.price) : ""])));
  const { error, submit } = useSubmit(onClose);

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(() => {
      const result = orderPurchaseRequests(requests.map((r) => r.id), supplierId, Object.fromEntries(Object.entries(prices).map(([k, v]) => [k, Number(v)])));
      return Promise.resolve(result).then((id) => navigate(`/purchasing/${id}`));
    }, "Draft purchase order created from the requests.");
  }

  return (
    <Modal open onClose={onClose} title={`Order ${requests.length} request${requests.length === 1 ? "" : "s"}`} description="The requests become one draft purchase order. It still needs submission and approval.">
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="space-y-1">
          <Label htmlFor="req-supplier" className="text-xs">Supplier</Label>
          <Select id="req-supplier" value={supplierId} onChange={(e) => setSupplierId(e.target.value)}>
            {suppliers.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
          </Select>
        </div>
        {productIds.map((id) => (
          <div key={id} className="grid grid-cols-[1fr_120px] items-center gap-3">
            <Label htmlFor={`price-${id}`} className="block text-[13px]">
              {productName(db, id)}
              <span className="block text-xs font-normal text-muted-foreground">
                {qty(requests.filter((r) => r.productId === id).reduce((s, r) => s + r.qty, 0))} in total
                {last[id] && ` · last bought at ${last[id]!.price}`}
              </span>
            </Label>
            <Input id={`price-${id}`} type="number" min="0" step="any" required placeholder="Unit price ₺" value={prices[id] ?? ""} onChange={(e) => setPrices({ ...prices, [id]: e.target.value })} />
          </div>
        ))}
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Create draft" />
      </form>
    </Modal>
  );
}

export function PurchaseRequestsPage() {
  const db = useDb();
  const { actor, can } = useActor();
  const [creating, setCreating] = useState(false);
  const [rejecting, setRejecting] = useState<PurchaseRequest | null>(null);
  const [selected, setSelected] = useState<string[]>([]);
  const [ordering, setOrdering] = useState(false);
  const buyer = can("purchase.write");
  const canRequest = actor.role === "employee" || can("stock.read") || can("production.write") || buyer;
  const toggle = (id: string) => setSelected((current) => (current.includes(id) ? current.filter((x) => x !== id) : [...current, id]));

  const columns: Column<PurchaseRequest>[] = [
    ...(buyer
      ? [{
          header: "",
          cell: (r: PurchaseRequest) => r.status === "Open" ? <input type="checkbox" aria-label={`Select ${r.id}`} checked={selected.includes(r.id)} onChange={() => toggle(r.id)} /> : null,
          text: () => "",
        }]
      : []),
    { header: "No", cell: (r) => r.id, mono: true, sort: (r) => r.id },
    { header: "Product", cell: (r) => <span className="font-medium">{productName(db, r.productId)}</span>, sort: (r) => productName(db, r.productId) },
    { header: "Quantity", align: "right", mono: true, cell: (r) => qty(r.qty), sort: (r) => r.qty },
    { header: "Reason", cell: (r) => r.reason },
    { header: "Requested by", cell: (r) => r.requestedBy, optional: true },
    { header: "Date", cell: (r) => date(r.date), mono: true, sort: (r) => r.date },
    { header: "Status", cell: (r) => <StatusBadge status={r.status} />, sort: (r) => r.status },
    {
      header: "Result",
      cell: (r) => r.orderId ? (can("purchase.read") ? <Link className="num text-primary hover:underline" to={`/purchasing/${r.orderId}`}>{r.orderId}</Link> : r.orderId) : r.decisionNote ?? "—",
      text: (r) => r.orderId ?? r.decisionNote ?? "",
    },
    ...(buyer
      ? [{ header: "", align: "right" as const, cell: (r: PurchaseRequest) => r.status === "Open" ? <Button size="sm" variant="ghost" onClick={() => setRejecting(r)}>Reject</Button> : null, text: () => "" }]
      : []),
  ];

  const products = db.products.filter((p) => p.active);
  return (
    <>
      <PageHeader
        title="Purchase requests"
        description="Ask purchasing for goods. Purchasing turns open requests into a draft order, which then goes through the normal approval."
        actions={
          <>
            {buyer && <Button variant="outline" disabled={selected.length === 0} onClick={() => setOrdering(true)}>Create draft order ({selected.length})</Button>}
            {canRequest && <Button onClick={() => setCreating(true)}><Plus />New request</Button>}
          </>
        }
      />
      <Card>
        <DataTable caption="Purchase requests" columns={columns} rows={db.purchaseRequests} rowKey={(r) => r.id} search={(r) => `${r.id} ${productName(db, r.productId)} ${r.reason}`} searchPlaceholder="Search requests" emptyTitle="No purchase requests" />
      </Card>
      <FormDialog
        open={creating}
        onClose={() => setCreating(false)}
        title="New purchase request"
        fields={[
          { name: "productId", label: "Product", type: "select", options: products.map((p) => ({ value: p.id, label: p.name })), full: true },
          { name: "qty", label: "Quantity", type: "number", min: 0.0001, required: true },
          { name: "reason", label: "Reason", type: "textarea", required: true, full: true },
        ]}
        initial={{ productId: products[0]?.id ?? "", qty: "1" }}
        success="Request sent to purchasing."
        onSubmit={(v) => createPurchaseRequest(v.productId, Number(v.qty), v.reason.trim())}
      />
      <FormDialog
        open={!!rejecting}
        onClose={() => setRejecting(null)}
        title={`Reject ${rejecting?.id ?? ""}`}
        fields={[{ name: "reason", label: "Reason", type: "textarea", required: true }]}
        submitLabel="Reject"
        danger
        success="Request rejected."
        onSubmit={(v) => rejectPurchaseRequest(rejecting!.id, rejecting!.version, v.reason)}
      />
      {ordering && <OrderDialog requests={db.purchaseRequests.filter((r) => selected.includes(r.id))} onClose={() => { setOrdering(false); setSelected([]); }} />}
    </>
  );
}
