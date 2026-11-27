import { useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import * as Dialog from "@radix-ui/react-dialog";
import { CornerDownLeft, Search } from "lucide-react";
import { partnerName, productName } from "@/data/selectors";
import { useDb } from "@/data/store";
import { useActor } from "@/hooks/use-auth";
import { NAV_GROUPS } from "@/lib/nav";
import { cn } from "@/lib/utils";

interface Entry {
  group: string;
  label: string;
  hint: string;
  to: string;
}

const fold = (value: string) => value.toLocaleLowerCase("en").normalize("NFD").replace(/[̀-ͯ]/g, "").replace(/ı/g, "i");

/** Global search: screens the user may open plus records already loaded for their role. */
function useEntries(): Entry[] {
  const db = useDb();
  const { can } = useActor();
  return useMemo(() => {
    const entries: Entry[] = [];
    for (const group of NAV_GROUPS)
      for (const item of group.items)
        if (!item.permission || can(item.permission)) entries.push({ group: "Pages", label: item.label, hint: group.label, to: item.to });
    if (can("sales.read") || can("purchase.read"))
      for (const o of db.orders)
        if (can(o.kind === "sales" ? "sales.read" : "purchase.read"))
          entries.push({ group: "Orders", label: o.id, hint: `${o.kind === "sales" ? "Sales" : "Purchase"} · ${partnerName(db, o.partnerId)} · ${o.status}`, to: `/${o.kind === "sales" ? "sales" : "purchasing"}/${o.id}` });
    if (can("finance.read"))
      for (const i of db.invoices) entries.push({ group: "Invoices", label: i.id, hint: partnerName(db, i.partnerId), to: `/invoices/${i.id}` });
    if (can("partners.read")) for (const p of db.partners) entries.push({ group: "Partners", label: p.name, hint: `${p.kind} · ${p.id}`, to: "/partners" });
    if (can("catalog.read") || can("stock.read")) for (const p of db.products) entries.push({ group: "Products", label: p.name, hint: p.id, to: can("stock.read") ? "/inventory" : "/catalog" });
    if (can("production.read"))
      for (const o of db.productionOrders) entries.push({ group: "Production", label: o.id, hint: `${productName(db, o.productId)} · ${o.status}`, to: `/production/${o.id}` });
    if (can("hr.read")) for (const e of db.employees) entries.push({ group: "People", label: e.name, hint: [e.title, e.department].filter(Boolean).join(" · ") || e.id, to: "/hr" });
    return entries;
  }, [db, can]);
}

export function CommandPalette({ open, onOpenChange }: { open: boolean; onOpenChange: (open: boolean) => void }) {
  const navigate = useNavigate();
  const entries = useEntries();
  const [query, setQuery] = useState("");
  const [active, setActive] = useState(0);

  useEffect(() => {
    if (open) {
      setQuery("");
      setActive(0);
    }
  }, [open]);

  const results = useMemo(() => {
    const needle = fold(query.trim());
    const matches = needle ? entries.filter((e) => fold(`${e.label} ${e.hint}`).includes(needle)) : entries.filter((e) => e.group === "Pages");
    // At most six per group so one large list never hides the others.
    const counts = new Map<string, number>();
    return matches.filter((e) => {
      const n = (counts.get(e.group) ?? 0) + 1;
      counts.set(e.group, n);
      return n <= 6;
    });
  }, [entries, query]);

  const go = (entry: Entry | undefined) => {
    if (!entry) return;
    onOpenChange(false);
    navigate(entry.to);
  };

  return (
    <Dialog.Root open={open} onOpenChange={onOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40 bg-black/40" />
        <Dialog.Content aria-describedby={undefined} className="fixed top-[12vh] left-1/2 z-50 w-[calc(100vw-2rem)] max-w-xl -translate-x-1/2 overflow-hidden rounded-xl border bg-card shadow-2xl">
          <Dialog.Title className="sr-only">Search</Dialog.Title>
          <div className="flex items-center gap-2 border-b px-4">
            <Search className="size-4 text-muted-foreground" aria-hidden />
            <input
              autoFocus
              aria-label="Search pages and records"
              placeholder="Search pages, orders, invoices, partners, products…"
              className="h-12 flex-1 bg-transparent text-sm outline-none placeholder:text-muted-foreground"
              value={query}
              onChange={(e) => {
                setQuery(e.target.value);
                setActive(0);
              }}
              onKeyDown={(e) => {
                if (e.key === "ArrowDown") { e.preventDefault(); setActive((i) => Math.min(i + 1, results.length - 1)); }
                if (e.key === "ArrowUp") { e.preventDefault(); setActive((i) => Math.max(i - 1, 0)); }
                if (e.key === "Enter") { e.preventDefault(); go(results[active]); }
              }}
            />
            <kbd className="rounded border px-1.5 py-0.5 text-[10px] text-muted-foreground">Esc</kbd>
          </div>
          <div role="listbox" className="max-h-[55vh] overflow-y-auto p-2">
            {results.length === 0 && <p className="px-3 py-8 text-center text-[13px] text-muted-foreground">No matches for “{query}”.</p>}
            {results.map((entry, index) => (
              <div key={`${entry.group}:${entry.label}:${entry.to}:${index}`}>
                {(index === 0 || results[index - 1].group !== entry.group) && <p className="px-2 pt-2 pb-1 text-[11px] font-medium text-muted-foreground">{entry.group}</p>}
                <button
                  type="button"
                  role="option"
                  aria-selected={index === active}
                  onMouseMove={() => setActive(index)}
                  onClick={() => go(entry)}
                  className={cn("flex w-full items-center gap-3 rounded-md px-2.5 py-2 text-left text-[13px]", index === active && "bg-muted")}
                >
                  <span className="truncate font-medium">{entry.label}</span>
                  <span className="truncate text-xs text-muted-foreground">{entry.hint}</span>
                  {index === active && <CornerDownLeft className="ml-auto size-3.5 shrink-0 text-muted-foreground" aria-hidden />}
                </button>
              </div>
            ))}
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
