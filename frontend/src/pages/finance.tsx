import { useEffect, useMemo, useState, type FormEvent, type ReactNode } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { ArrowLeft, Plus, Printer, Trash2 } from "lucide-react";
import { CashFlowCard } from "@/components/insights";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { DataTable, type Column } from "@/components/ui/data-table";
import { Modal, ModalFooter } from "@/components/ui/dialogs";
import { Input, Select } from "@/components/ui/input";
import { Badge, DefinitionList, EmptyState, ErrorNote, PageHeader, Stat, StatGrid, StatusBadge, Tabs, attempt, useSubmit, useTab } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import { parseBankCsv, reconcile, type StatementLine } from "@/data/reports";
import { accountName, invoiceCredited, invoiceOpen, productName, warehouseName, invoicePaid, invoiceStatus, linesTotal, partnerName, paymentUnallocated } from "@/data/selectors";
import { AttachmentsPanel } from "@/components/attachments";
import { allocatePayment, invoiceLineProduct, issueCreditNote, postManualJournal, recordPayment, reverseJournal, today, useDb } from "@/data/store";
import type { Account, Invoice, InvoiceLine, Journal, Payment } from "@/data/types";
import { useActor } from "@/hooks/use-auth";
import { date, money, qty, round2 } from "@/lib/format";

export function InvoicesPage() {
  const db = useDb();
  const navigate = useNavigate();
  const [tab, setTab] = useTab("sales");
  const rows = db.invoices.filter((i) => i.kind === tab);
  const columns: Column<Invoice>[] = [
    { header: "No", cell: (i) => i.id, mono: true, sort: (i) => i.id },
    { header: "Partner", cell: (i) => <span className="font-medium">{partnerName(db, i.partnerId)}</span>, sort: (i) => partnerName(db, i.partnerId) },
    { header: "Date", cell: (i) => date(i.date), mono: true, sort: (i) => i.date, optional: true },
    { header: "Due", cell: (i) => date(i.dueDate), mono: true, sort: (i) => i.dueDate },
    { header: "Total", align: "right", mono: true, cell: (i) => money(linesTotal(i.lines).gross), sort: (i) => linesTotal(i.lines).gross },
    { header: "Outstanding", align: "right", mono: true, cell: (i) => money(invoiceOpen(db, i)), sort: (i) => invoiceOpen(db, i) },
    { header: "Status", cell: (i) => <StatusBadge status={invoiceStatus(db, i, today())} /> },
  ];
  return (
    <>
      <PageHeader title="Invoices" description="Demo invoices are issued from deliveries and goods receipts. No real e-invoices are sent." />
      <div className="mb-4"><CashFlowCard /></div>
      <Tabs value={tab} onChange={setTab} tabs={[{ id: "sales", label: "Sales" }, { id: "purchase", label: "Purchases" }]} />
      <Card>
        <DataTable caption="Invoices" columns={columns} rows={rows} rowKey={(i) => i.id} onRowClick={(i) => navigate(`/invoices/${i.id}`)} search={(i) => `${i.id} ${partnerName(db, i.partnerId)}`} searchPlaceholder="Search no. or partner" emptyTitle="No invoices of this type" />
      </Card>
    </>
  );
}

export function InvoiceDetailPage() {
  const { id } = useParams();
  const db = useDb();
  const { can } = useActor();
  const [crediting, setCrediting] = useState(false);
  const invoice = db.invoices.find((i) => i.id === id);
  if (!invoice) return <EmptyState title="Invoice not found" />;
  const total = linesTotal(invoice.lines);
  const allocations = db.payments.flatMap((p) => p.allocations.filter((a) => a.invoiceId === invoice.id).map((a) => ({ ...a, payment: p })));
  const columns: Column<InvoiceLine>[] = [
    { header: "Description", cell: (l) => <span className="font-medium">{l.description}</span> },
    { header: "Quantity", align: "right", mono: true, cell: (l) => qty(l.qty) },
    { header: "Unit price", align: "right", mono: true, cell: (l) => money(l.price) },
    { header: "VAT", align: "right", mono: true, cell: (l) => `${l.vat}%`, optional: true },
    { header: "Net", align: "right", mono: true, cell: (l) => money(l.qty * l.price) },
  ];
  const orderPath = `/${invoice.kind === "sales" ? "sales" : "purchasing"}/${invoice.orderId}`;
  const credits = db.creditNotes.filter((c) => c.invoiceId === invoice.id);
  const canCredit = invoice.kind === "sales" && can("finance.write") && invoiceOpen(db, invoice) > 0;
  return (
    <>
      <PageHeader
        back={<Link to="/invoices" className="mb-2 inline-flex items-center gap-1 text-xs text-muted-foreground hover:text-foreground print:hidden"><ArrowLeft className="size-3.5" />Invoices</Link>}
        title={<span className="flex items-center gap-2.5">{invoice.id}<StatusBadge status={invoiceStatus(db, invoice, today())} /></span>}
        description={partnerName(db, invoice.partnerId)}
        actions={
          <>
            {canCredit && <Button variant="outline" onClick={() => setCrediting(true)}>Credit note</Button>}
            <Button variant="outline" onClick={() => window.print()}><Printer />Print / PDF</Button>
          </>
        }
      />
      <div className="space-y-4">
        <Card>
          <DefinitionList
            items={[
              ["Invoice date", date(invoice.date)],
              ["Due date", date(invoice.dueDate)],
              ["Order", <Link className="num text-primary hover:underline" to={orderPath}>{invoice.orderId}</Link>],
              ["Journal entry", <span className="num">{invoice.journalId}</span>],
              ["Net", <span className="num">{money(total.net)}</span>],
              ["VAT (demo)", <span className="num">{money(total.vat)}</span>],
              ["Total", <span className="num">{money(total.gross)}</span>],
              ["Outstanding", <span className="num">{money(invoiceOpen(db, invoice))}</span>],
              ...(credits.length ? [["Credited", <span className="num">{money(invoiceCredited(db, invoice))}</span>] as [string, ReactNode]] : []),
            ]}
          />
        </Card>
        <Card>
          <CardHeader title="Lines" />
          <DataTable caption="Invoice lines" columns={columns} rows={invoice.lines} rowKey={(l) => l.description} />
        </Card>
        {credits.length > 0 && (
          <Card>
            <CardHeader title="Credit notes" />
            <ul>
              {credits.map((c) => (
                <li key={c.id} className="border-b px-4 py-2.5 text-[13px] last:border-b-0">
                  <div className="flex justify-between gap-3"><span><span className="num font-medium">{c.id}</span><span className="ml-2 text-xs text-muted-foreground">{date(c.date)}</span></span><span className="num">{money(c.total)}</span></div>
                  <p className="mt-0.5 text-xs text-muted-foreground">{c.lines.map((l) => `${productName(db, l.productId)} × ${qty(l.qty)}`).join(", ")} · {c.reason}{c.warehouseId ? ` · returned to ${warehouseName(db, c.warehouseId)}` : ""}</p>
                </li>
              ))}
            </ul>
          </Card>
        )}
        <Card>
          <CardHeader title="Payment allocations" description={`Paid ${money(invoicePaid(db, invoice))}`} />
          {allocations.length === 0 ? (
            <EmptyState title="No payments allocated to this invoice" />
          ) : (
            <ul>
              {allocations.map((a, index) => (
                <li key={index} className="flex justify-between gap-3 border-b px-4 py-2.5 text-[13px] last:border-b-0">
                  <span><span className="num">{a.payment.id}</span><span className="ml-2 text-xs text-muted-foreground">{date(a.payment.date)}</span></span>
                  <span className="num">{money(a.amount)}</span>
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>
      <div className="mt-4"><AttachmentsPanel targetType="Invoice" targetId={invoice.id} canEdit={can("finance.write")} /></div>
      {crediting && <CreditNoteDialog invoice={invoice} onClose={() => setCrediting(false)} />}
    </>
  );
}

function CreditNoteDialog({ invoice, onClose }: { invoice: Invoice; onClose: () => void }) {
  const db = useDb();
  const [quantities, setQuantities] = useState<Record<string, string>>({});
  const [reason, setReason] = useState("");
  const [warehouseId, setWarehouseId] = useState("");
  const { error, submit } = useSubmit(onClose);
  const credited = (productId: string) => db.creditNotes.filter((c) => c.invoiceId === invoice.id).flatMap((c) => c.lines).filter((l) => l.productId === productId).reduce((s, l) => s + l.qty, 0);
  const rows = invoice.lines.map((l) => ({ ...l, productId: invoiceLineProduct(db, l) })).filter((l) => l.productId);
  const total = linesTotal(rows.map((r) => ({ qty: Number(quantities[r.productId]) || 0, price: r.price, vat: r.vat }))).gross;

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(() => issueCreditNote(invoice.id, Object.fromEntries(Object.entries(quantities).map(([k, v]) => [k, Number(v) || 0])), reason, warehouseId || undefined), "Credit note issued.");
  }

  return (
    <Modal open onClose={onClose} wide title={`Credit note · ${invoice.id}`} description={`Open balance ${money(invoiceOpen(db, invoice))}. The credit cannot exceed the unpaid amount.`}>
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="space-y-1.5">
          {rows.map((r) => (
            <div key={r.productId} className="grid grid-cols-[1fr_110px] items-center gap-3">
              <Label htmlFor={`cn-${r.productId}`} className="text-[13px] font-normal">{r.description}<span className="ml-2 text-xs text-muted-foreground">invoiced {qty(r.qty)}, credited {qty(credited(r.productId))} · {money(r.price)}</span></Label>
              <Input id={`cn-${r.productId}`} type="number" min="0" max={r.qty - credited(r.productId)} step="any" value={quantities[r.productId] ?? ""} onChange={(e) => setQuantities({ ...quantities, [r.productId]: e.target.value })} />
            </div>
          ))}
        </div>
        <div className="grid gap-3 sm:grid-cols-2">
          <div className="space-y-1">
            <Label htmlFor="cn-reason" className="text-xs">Reason</Label>
            <Input id="cn-reason" required value={reason} onChange={(e) => setReason(e.target.value)} />
          </div>
          <div className="space-y-1">
            <Label htmlFor="cn-wh" className="text-xs">Goods returned to</Label>
            <Select id="cn-wh" value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
              <option value="">No goods returned (price correction)</option>
              {db.warehouses.filter((w) => w.active).map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
            </Select>
          </div>
        </div>
        <p className="text-right text-xs text-muted-foreground">Credit incl. VAT <span className="num text-foreground">{money(total)}</span></p>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Issue credit note" danger />
      </form>
    </Modal>
  );
}

function PaymentDialog({ existing, onClose }: { existing?: Payment; onClose: () => void }) {
  const db = useDb();
  const [kind, setKind] = useState<Payment["kind"]>(existing?.kind ?? "Collection");
  const partnerKind = kind === "Collection" ? "Customer" : "Supplier";
  const partners = db.partners.filter((p) => p.kind === partnerKind);
  const [partnerId, setPartnerId] = useState(existing?.partnerId ?? partners[0]?.id ?? "");
  const [amount, setAmount] = useState("");
  const [method, setMethod] = useState<Payment["method"]>("Bank");
  const [allocations, setAllocations] = useState<Record<string, string>>({});
  const { error, submit } = useSubmit(onClose);

  useEffect(() => {
    if (existing) return;
    setPartnerId(db.partners.find((p) => p.kind === partnerKind)?.id ?? "");
    setAllocations({});
    // Changing the type resets the partner and allocation selection.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [kind]);

  const invoices = db.invoices.filter((i) => i.partnerId === partnerId && invoiceOpen(db, i) > 0);
  const allocated = round2(Object.values(allocations).reduce((s, v) => s + (Number(v) || 0), 0));
  const available = existing ? paymentUnallocated(existing) : Number(amount) || 0;

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const rows = Object.entries(allocations).map(([invoiceId, value]) => ({ invoiceId, amount: Number(value) || 0 })).filter((a) => a.amount > 0);
    submit(
      () => (existing ? allocatePayment(existing.id, rows) : recordPayment({ kind, partnerId, amount: Number(amount), method, allocations: rows })),
      existing ? "Allocation saved." : `${kind} saved.`,
    );
  }

  return (
    <Modal open onClose={onClose} wide title={existing ? `Allocate payment · ${existing.id}` : "New payment or collection"} description={existing ? `Unallocated ${money(available)}` : undefined}>
      <form onSubmit={handleSubmit} className="space-y-3">
        {!existing && (
          <div className="grid grid-cols-2 gap-3">
            <div className="space-y-1">
              <Label htmlFor="kind" className="text-xs">Type</Label>
              <Select id="kind" value={kind} onChange={(e) => setKind(e.target.value as Payment["kind"])}><option>Collection</option><option>Payment</option></Select>
            </div>
            <div className="space-y-1">
              <Label htmlFor="method" className="text-xs">Account</Label>
              <Select id="method" value={method} onChange={(e) => setMethod(e.target.value as Payment["method"])}><option>Bank</option><option>Cash</option></Select>
            </div>
            <div className="space-y-1">
              <Label htmlFor="pay-partner" className="text-xs">{partnerKind}</Label>
              <Select id="pay-partner" value={partnerId} onChange={(e) => { setPartnerId(e.target.value); setAllocations({}); }}>
                {partners.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
              </Select>
            </div>
            <div className="space-y-1">
              <Label htmlFor="amount" className="text-xs">Amount (₺)</Label>
              <Input id="amount" type="number" min="0" step="0.01" required value={amount} onChange={(e) => setAmount(e.target.value)} />
            </div>
          </div>
        )}
        <fieldset>
          <legend className="mb-1.5 text-xs font-medium">Allocate to open invoices</legend>
          {invoices.length === 0 ? (
            <p className="rounded-md bg-muted px-3 py-2 text-xs text-muted-foreground">This partner has no open invoices.</p>
          ) : (
            <div className="space-y-1.5">
              {invoices.map((invoice) => (
                <div key={invoice.id} className="grid grid-cols-[1fr_120px] items-center gap-3">
                  <Label htmlFor={invoice.id} className="text-[13px] font-normal">
                    <span className="num">{invoice.id}</span>
                    <span className="ml-2 text-xs text-muted-foreground">Outstanding {money(invoiceOpen(db, invoice))}</span>
                  </Label>
                  <Input id={invoice.id} type="number" min="0" step="0.01" value={allocations[invoice.id] ?? ""} onChange={(e) => setAllocations({ ...allocations, [invoice.id]: e.target.value })} />
                </div>
              ))}
            </div>
          )}
          <p className="mt-2 text-right text-xs text-muted-foreground">
            Allocated <span className="num text-foreground">{money(allocated)}</span> / <span className="num">{money(available)}</span>
          </p>
        </fieldset>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Save" />
      </form>
    </Modal>
  );
}

export function PaymentsPage() {
  const db = useDb();
  const { can } = useActor();
  const [dialog, setDialog] = useState<Payment | "new" | null>(null);
  const [tab, setTab] = useTab("list");
  const writable = can("finance.write");
  const columns: Column<Payment>[] = [
    { header: "No", cell: (p) => p.id, mono: true, sort: (p) => p.id },
    { header: "Type", cell: (p) => <Badge tone={p.kind === "Collection" ? "ok" : "neutral"}>{p.kind}</Badge> },
    { header: "Partner", cell: (p) => <span className="font-medium">{partnerName(db, p.partnerId)}</span>, sort: (p) => partnerName(db, p.partnerId) },
    { header: "Date", cell: (p) => date(p.date), mono: true, sort: (p) => p.date, optional: true },
    { header: "Account", cell: (p) => p.method, optional: true },
    { header: "Amount", align: "right", mono: true, cell: (p) => money(p.amount), sort: (p) => p.amount },
    { header: "Unallocated", align: "right", mono: true, cell: (p) => money(paymentUnallocated(p)) },
    {
      header: "Actions",
      align: "right",
      cell: (p) => (writable && paymentUnallocated(p) > 0 ? <Button size="sm" variant="outline" onClick={() => setDialog(p)}>Allocate</Button> : null),
    },
  ];
  return (
    <>
      <PageHeader
        title="Payments"
        description="Allocation is limited to the remaining amount of both the payment and the invoice. No bank transfers are made."
        actions={writable && <Button onClick={() => setDialog("new")}><Plus />New record</Button>}
      />
      <Tabs value={tab} onChange={setTab} tabs={[{ id: "list", label: "Payments" }, { id: "bank", label: "Bank reconciliation" }]} />
      {tab === "bank" ? <BankReconciliation /> : <Card>
        <DataTable caption="Payments" columns={columns} rows={db.payments} rowKey={(p) => p.id} search={(p) => `${p.id} ${partnerName(db, p.partnerId)}`} searchPlaceholder="Search no. or partner" />
      </Card>}
      {dialog && <PaymentDialog key={dialog === "new" ? "new" : dialog.id} existing={dialog === "new" ? undefined : dialog} onClose={() => setDialog(null)} />}
    </>
  );
}

function JournalDialog({ onClose }: { onClose: () => void }) {
  const db = useDb();
  const blank = { account: db.accounts[0].code, debit: "", credit: "", costCenter: "" };
  const [description, setDescription] = useState("");
  const [lines, setLines] = useState([blank, { ...blank, account: db.accounts[1].code }]);
  const { error, submit } = useSubmit(onClose);
  const debit = round2(lines.reduce((s, l) => s + (Number(l.debit) || 0), 0));
  const credit = round2(lines.reduce((s, l) => s + (Number(l.credit) || 0), 0));
  const patch = (index: number, change: Partial<typeof blank>) => setLines(lines.map((l, i) => (i === index ? { ...l, ...change } : l)));

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(() => postManualJournal(description.trim(), lines.map((l) => ({ account: l.account, debit: Number(l.debit) || 0, credit: Number(l.credit) || 0, costCenter: l.costCenter.trim() || undefined }))), "Journal entry saved.");
  }

  return (
    <Modal open onClose={onClose} wide title="New journal entry" description="Posted entries are never edited; they are corrected with a reversal.">
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="space-y-1">
          <Label htmlFor="desc" className="text-xs">Description</Label>
          <Input id="desc" required value={description} onChange={(e) => setDescription(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          {lines.map((line, index) => (
            <div key={index} className="grid grid-cols-[1fr_92px_92px_110px_32px] gap-1.5">
              <Select aria-label="Account" value={line.account} onChange={(e) => patch(index, { account: e.target.value })}>
                {db.accounts.map((a) => <option key={a.code} value={a.code}>{a.code} {a.name}</option>)}
              </Select>
              <Input aria-label="Debit" placeholder="Debit" type="number" min="0" step="0.01" value={line.debit} onChange={(e) => patch(index, { debit: e.target.value })} />
              <Input aria-label="Credit" placeholder="Credit" type="number" min="0" step="0.01" value={line.credit} onChange={(e) => patch(index, { credit: e.target.value })} />
              <Input aria-label="Cost center" placeholder="Cost center" maxLength={40} list="cost-centers" value={line.costCenter} onChange={(e) => patch(index, { costCenter: e.target.value })} />
              <Button variant="ghost" size="icon" className="size-8" aria-label="Remove line" disabled={lines.length <= 2} onClick={() => setLines(lines.filter((_, i) => i !== index))}><Trash2 /></Button>
            </div>
          ))}
        </div>
        <datalist id="cost-centers">
          {[...new Set([...db.employees.map((e) => e.department).filter(Boolean), ...db.journals.flatMap((j) => j.lines.map((l) => l.costCenter ?? "")).filter(Boolean)])].map((c) => <option key={c} value={c} />)}
        </datalist>
        <div className="flex items-center justify-between">
          <Button variant="ghost" size="sm" onClick={() => setLines([...lines, blank])}><Plus />Add line</Button>
          <span className={debit === credit ? "text-xs text-muted-foreground" : "text-xs text-bad"}>
            Debit <span className="num">{money(debit)}</span> · Credit <span className="num">{money(credit)}</span>{debit !== credit && " · Unbalanced"}
          </span>
        </div>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel="Save entry" />
      </form>
    </Modal>
  );
}

export function AccountingPage() {
  const db = useDb();
  const { can } = useActor();
  const [tab, setTab] = useTab("journal");
  const [creating, setCreating] = useState(false);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const selected = db.journals.find((j) => j.id === selectedId);
  const writable = can("finance.write");

  const trial = useMemo(
    () =>
      db.accounts
        .map((account) => {
          const lines = db.journals.flatMap((j) => j.lines).filter((l) => l.account === account.code);
          const debit = round2(lines.reduce((s, l) => s + l.debit, 0));
          const credit = round2(lines.reduce((s, l) => s + l.credit, 0));
          return { ...account, debit, credit, balance: round2(debit - credit) };
        })
        .filter((row) => row.debit || row.credit),
    [db.accounts, db.journals],
  );
  type TrialRow = Account & { debit: number; credit: number; balance: number };
  const revenue = -trial.filter((r) => r.type === "Revenue").reduce((s, r) => s + r.balance, 0);
  const expense = trial.filter((r) => r.type === "Expense").reduce((s, r) => s + r.balance, 0);
  const statusOf = (j: Journal) => (j.reversedBy ? "Reversed" : j.reversalOf ? "Reversal" : "Posted");
  const total = (j: Journal) => j.lines.reduce((s, l) => s + l.debit, 0);

  const journalColumns: Column<Journal>[] = [
    { header: "No", cell: (j) => j.id, mono: true, sort: (j) => j.id },
    { header: "Date", cell: (j) => date(j.date), mono: true, sort: (j) => j.date },
    { header: "Description", cell: (j) => <span className="font-medium">{j.description}</span> },
    { header: "Source", cell: (j) => j.source, mono: true, optional: true },
    { header: "Amount", align: "right", mono: true, cell: (j) => money(total(j)), sort: total },
    { header: "Status", cell: (j) => <StatusBadge status={statusOf(j)} /> },
  ];
  const trialColumns: Column<TrialRow>[] = [
    { header: "Account", cell: (r) => r.code, mono: true, sort: (r) => r.code },
    { header: "Name", cell: (r) => <span className="font-medium">{r.name}</span> },
    { header: "Type", cell: (r) => r.type, optional: true },
    { header: "Debit", align: "right", mono: true, cell: (r) => money(r.debit) },
    { header: "Credit", align: "right", mono: true, cell: (r) => money(r.credit) },
    { header: "Balance", align: "right", mono: true, cell: (r) => money(r.balance), sort: (r) => r.balance },
  ];

  return (
    <>
      <PageHeader title="Accounting" description="Journal entries linked to source documents, plus summary reports." actions={writable && <Button onClick={() => setCreating(true)}><Plus />New entry</Button>} />
      <StatGrid>
        <Stat label="Revenue" value={money(revenue)} />
        <Stat label="Expense" value={money(expense)} />
        <Stat label="Period result" value={money(round2(revenue - expense))} />
        <Stat label="Journal entries" value={db.journals.length} />
      </StatGrid>
      <Tabs value={tab} onChange={setTab} tabs={[{ id: "journal", label: "Journal" }, { id: "trial", label: "Trial balance" }]} />
      <Card>
        {tab === "journal" ? (
          <DataTable caption="Journal" columns={journalColumns} rows={[...db.journals].sort((a, b) => b.date.localeCompare(a.date) || b.id.localeCompare(a.id))} rowKey={(j) => j.id} onRowClick={(j) => setSelectedId(j.id)} search={(j) => `${j.id} ${j.description} ${j.source}`} searchPlaceholder="Search no., description or source" />
        ) : (
          <DataTable caption="Trial balance" columns={trialColumns} rows={trial} rowKey={(r) => r.code} pageSize={20} />
        )}
      </Card>
      {creating && <JournalDialog onClose={() => setCreating(false)} />}
      {selected && (
        <Modal open wide onClose={() => setSelectedId(null)} title={`${selected.id} · ${selected.description}`} description={`${date(selected.date)} · Source: ${selected.source}`}>
          <table className="w-full text-[13px]">
            <caption className="sr-only">Journal lines</caption>
            <thead><tr className="border-b text-left text-xs text-muted-foreground"><th className="py-1.5 font-medium">Account</th><th className="py-1.5 text-right font-medium">Debit</th><th className="py-1.5 text-right font-medium">Credit</th></tr></thead>
            <tbody>
              {selected.lines.map((line, index) => (
                <tr key={index} className="border-b last:border-b-0">
                  <td className="py-1.5"><span className="num mr-2">{line.account}</span>{accountName(db, line.account)}{line.costCenter && <span className="ml-2"><Badge>{line.costCenter}</Badge></span>}</td>
                  <td className="num py-1.5 text-right">{line.debit ? money(line.debit) : "—"}</td>
                  <td className="num py-1.5 text-right">{line.credit ? money(line.credit) : "—"}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {selected.reversedBy && <p className="mt-3 text-xs text-muted-foreground">Reversed by: <span className="num">{selected.reversedBy}</span></p>}
          {selected.reversalOf && <p className="mt-3 text-xs text-muted-foreground">Reversal of: <span className="num">{selected.reversalOf}</span></p>}
          {writable && selected.source === "Manual" && !selected.reversedBy && !selected.reversalOf && (
            <div className="mt-4 flex justify-end">
              <Button variant="destructive" onClick={() => attempt(() => Promise.resolve(reverseJournal(selected.id)).then(() => setSelectedId(null)), "Reversal created.")}>Create reversal</Button>
            </div>
          )}
        </Modal>
      )}
    </>
  );
}

/** Read-only check of a bank statement export against recorded bank payments. Nothing is posted from here. */
function BankReconciliation() {
  const db = useDb();
  const [parsed, setParsed] = useState<{ lines: StatementLine[]; errors: string[] } | null>(null);
  const result = parsed ? reconcile(db, parsed.lines) : null;
  const matched = result?.matches.filter((m) => m.payment).length ?? 0;
  return (
    <div className="space-y-4">
      <Card>
        <CardHeader title="Bank statement" description="Upload a CSV with date, description and amount (incoming positive, outgoing negative). Lines are matched to bank payments with the same amount within 3 days." />
        <div className="flex flex-wrap items-center gap-3 p-3">
          <Input aria-label="Statement CSV" type="file" accept=".csv,text/csv" className="w-72" onChange={(e) => { const file = e.target.files?.[0]; if (file) void file.text().then((t) => setParsed(parseBankCsv(t))); }} />
          {parsed && <span className="text-xs text-muted-foreground">{parsed.lines.length} line(s) read · {matched} matched · {parsed.lines.length - matched} not in the ERP</span>}
        </div>
        {parsed?.errors.length ? <p className="px-3 pb-3 text-xs text-bad">{parsed.errors.slice(0, 5).join(" · ")}</p> : null}
      </Card>
      {result && (
        <>
          <StatGrid count={3}>
            <Stat label="Matched lines" value={matched} />
            <Stat label="Statement lines not recorded" value={result.matches.length - matched} tone={result.matches.length - matched ? "warn" : undefined} />
            <Stat label="ERP bank payments not on the statement" value={result.unrecorded.length} tone={result.unrecorded.length ? "warn" : undefined} />
          </StatGrid>
          <Card>
            <DataTable<(typeof result.matches)[number]>
              caption="Statement matching"
              columns={[
                { header: "Row", cell: (m) => m.line.index, mono: true },
                { header: "Date", cell: (m) => date(m.line.date), mono: true },
                { header: "Description", cell: (m) => m.line.description },
                { header: "Amount", align: "right", mono: true, cell: (m) => money(m.line.amount) },
                { header: "ERP payment", cell: (m) => (m.payment ? <span className="num">{m.payment.id} · {partnerName(db, m.payment.partnerId)}</span> : <Badge tone="warn">Not recorded</Badge>), text: (m) => m.payment?.id ?? "Not recorded" },
              ]}
              rows={result.matches}
              rowKey={(m) => String(m.line.index)}
              pageSize={20}
            />
          </Card>
          {result.unrecorded.length > 0 && (
            <Card>
              <CardHeader title="Recorded in the ERP but missing from the statement" />
              <DataTable<Payment>
                caption="Unmatched ERP payments"
                columns={[
                  { header: "No", cell: (p) => p.id, mono: true },
                  { header: "Date", cell: (p) => date(p.date), mono: true },
                  { header: "Partner", cell: (p) => partnerName(db, p.partnerId) },
                  { header: "Amount", align: "right", mono: true, cell: (p) => money(p.kind === "Collection" ? p.amount : -p.amount) },
                ]}
                rows={result.unrecorded}
                rowKey={(p) => p.id}
              />
            </Card>
          )}
        </>
      )}
    </div>
  );
}
