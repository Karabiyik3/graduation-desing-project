import { useState, useSyncExternalStore, type ReactNode } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { CheckCircle2, ChevronRight, CircleAlert, Inbox, X, type LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";
import { t, tn } from "@/lib/i18n";

/* Page header */

export function PageHeader({
  title,
  description,
  actions,
  back,
}: {
  title: ReactNode;
  description?: ReactNode;
  actions?: ReactNode;
  back?: ReactNode;
}) {
  return (
    <div className="mb-5">
      {back}
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div className="min-w-0">
          <h1 className="text-xl font-semibold tracking-tight">{tn(title)}</h1>
          {description && <p className="mt-0.5 max-w-2xl text-[13px] text-muted-foreground">{tn(description)}</p>}
        </div>
        {actions && <div className="flex flex-wrap items-center gap-2 print:hidden">{actions}</div>}
      </div>
    </div>
  );
}

/* Status badge: colour never carries meaning alone; the label is always visible. */

type Tone = "ok" | "warn" | "bad" | "info" | "neutral";

const TONES: Record<Tone, string> = {
  ok: "bg-ok-soft text-ok",
  warn: "bg-warn-soft text-warn",
  bad: "bg-bad-soft text-bad",
  info: "bg-info-soft text-info",
  neutral: "bg-muted text-muted-foreground",
};

const STATUS_TONES: Record<string, Tone> = {
  Active: "ok",
  Inactive: "neutral",
  Draft: "neutral",
  Quote: "info",
  Return: "warn",
  Closed: "neutral",
  New: "info",
  Screened: "info",
  Shortlisted: "ok",
  Interview: "info",
  Hired: "ok",
  Strong: "ok",
  Medium: "warn",
  Weak: "neutral",
  Unscored: "neutral",
  Extracted: "ok",
  Unreadable: "warn",
  "Pending Approval": "warn",
  Pending: "warn",
  Approved: "info",
  Rejected: "bad",
  Partial: "warn",
  Completed: "ok",
  Open: "info",
  "Partially Paid": "warn",
  Paid: "ok",
  "Overdue": "bad",
  Planned: "info",
  Success: "ok",
  Measured: "ok",
  Estimated: "warn",
  Unknown: "neutral",
  Posted: "ok",
  Reversed: "neutral",
  Reversal: "info",
  Cancelled: "neutral",
  Expired: "neutral",
  Ordered: "ok",
  Passed: "ok",
  Failed: "bad",
  Receipt: "info",
  Delivery: "neutral",
};

const STATUS_LABELS: Record<string, string> = {
  Measured: "Measured",
  Estimated: "Estimated",
  Unknown: "Unknown",
};

export function Badge({ children, tone = "neutral" }: { children: ReactNode; tone?: Tone }) {
  return (
    <span className={cn("inline-flex items-center gap-1.5 rounded px-1.5 py-0.5 text-[11.5px] font-medium whitespace-nowrap", TONES[tone])}>
      {children}
    </span>
  );
}

export function StatusBadge({ status }: { status: string }) {
  return (
    <Badge tone={STATUS_TONES[status] ?? "neutral"}>
      <span aria-hidden className="size-1.5 rounded-full bg-current" />
      {t(STATUS_LABELS[status] ?? status)}
    </Badge>
  );
}

/* Tabs: the selected tab is kept in the URL. */

export function useTab(defaultTab: string) {
  const [params, setParams] = useSearchParams();
  const tab = params.get("tab") ?? defaultTab;
  return [tab, (next: string) => setParams({ tab: next }, { replace: true })] as const;
}

export function Tabs({
  tabs,
  value,
  onChange,
}: {
  tabs: { id: string; label: string; count?: number }[];
  value: string;
  onChange: (id: string) => void;
}) {
  return (
    <div role="tablist" className="mb-4 flex gap-1 overflow-x-auto border-b">
      {tabs.map((tab) => (
        <button
          key={tab.id}
          role="tab"
          type="button"
          aria-selected={tab.id === value}
          onClick={() => onChange(tab.id)}
          className={cn(
            "-mb-px flex items-center gap-1.5 border-b-2 px-3 py-2 text-[13px] font-medium whitespace-nowrap",
            tab.id === value
              ? "border-primary text-foreground"
              : "border-transparent text-muted-foreground hover:text-foreground",
          )}
        >
          {t(tab.label)}
          {tab.count !== undefined && <span className="num rounded bg-muted px-1 text-[11px]">{tab.count}</span>}
        </button>
      ))}
    </div>
  );
}

/* Summary value */

/** Summary value. With `to` the whole card links to the screen behind the number. */
export function Stat({
  label,
  value,
  hint,
  tone,
  icon: Icon,
  to,
}: {
  label: string;
  value: ReactNode;
  hint?: ReactNode;
  tone?: "warn" | "bad";
  icon?: LucideIcon;
  to?: string;
}) {
  const body = (
    <>
      <div className="flex items-start justify-between gap-2">
        <p className="line-clamp-2 text-xs leading-snug text-muted-foreground">{t(label)}</p>
        {Icon && (
          <span className={cn("flex size-7 shrink-0 items-center justify-center rounded-md bg-primary-soft text-on-primary-soft", tone === "warn" && "bg-warn-soft text-warn", tone === "bad" && "bg-bad-soft text-bad")}>
            <Icon className="size-3.5" aria-hidden />
          </span>
        )}
      </div>
      <p className="num mt-1.5 truncate text-lg font-semibold tracking-tight sm:text-[22px]" title={typeof value === "string" ? value : undefined}>{value}</p>
      {hint && (
        <p className={cn("mt-0.5 flex items-center gap-1 truncate text-xs text-muted-foreground", tone === "warn" && "text-warn", tone === "bad" && "text-bad")}>
          <span className="truncate">{tn(hint)}</span>
          {to && <ChevronRight className="ml-auto size-3.5 shrink-0 opacity-0 transition-opacity group-hover:opacity-60" aria-hidden />}
        </p>
      )}
    </>
  );
  const frame = "rounded-lg border bg-card px-4 py-3";
  return to ? (
    <Link to={to} className={cn(frame, "group block transition hover:border-input hover:shadow-sm")}>{body}</Link>
  ) : (
    <div className={frame}>{body}</div>
  );
}

/** Up to four columns; with fewer stats the columns shrink so the row still spans the page. */
const STAT_COLUMNS = ["grid-cols-1", "grid-cols-1", "grid-cols-2", "grid-cols-2 lg:grid-cols-3", "grid-cols-2 lg:grid-cols-4"];

export function StatGrid({ children, count = 4 }: { children: ReactNode; count?: number }) {
  return <div className={cn("mb-5 grid gap-3", STAT_COLUMNS[Math.min(Math.max(count, 1), 4)])}>{children}</div>;
}

export function EmptyState({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="flex flex-col items-center px-4 py-10 text-center">
      <Inbox className="mb-2 size-5 text-muted-foreground" aria-hidden />
      <p className="text-[13px] font-medium">{t(title)}</p>
      {children && <p className="mt-1 max-w-sm text-xs text-muted-foreground">{children}</p>}
    </div>
  );
}

export function DefinitionList({ items }: { items: [string, ReactNode][] }) {
  return (
    <dl className="grid grid-cols-2 gap-x-4 gap-y-3 p-4 sm:grid-cols-4">
      {items.map(([label, value]) => (
        <div key={label} className="min-w-0">
          <dt className="text-xs text-muted-foreground">{t(label)}</dt>
          <dd className="mt-0.5 text-[13px] font-medium break-words">{value}</dd>
        </div>
      ))}
    </dl>
  );
}

export function ErrorNote({ children }: { children: ReactNode }) {
  return (
    <p role="alert" className="flex items-start gap-2 rounded-md bg-bad-soft px-3 py-2 text-[13px] text-bad">
      <CircleAlert className="mt-0.5 size-4 shrink-0" aria-hidden />
      <span>{children}</span>
    </p>
  );
}

/* Notifications */

interface Toast {
  id: number;
  message: string;
  kind: "ok" | "error";
}

let toasts: Toast[] = [];
let toastId = 0;
const toastListeners = new Set<() => void>();
const publishToasts = (next: Toast[]) => {
  toasts = next;
  toastListeners.forEach((listener) => listener());
};

export function toast(message: string, kind: Toast["kind"] = "ok") {
  const id = (toastId += 1);
  publishToasts([...toasts, { id, message, kind }]);
  window.setTimeout(() => publishToasts(toasts.filter((t) => t.id !== id)), 4500);
}

/** For one-click actions: reports success or the business-rule error. */
export function attempt(fn: () => unknown, success: string) {
  const fail = (error: unknown) => toast(error instanceof Error ? error.message : "The action could not be completed.", "error");
  try {
    const result = fn();
    if (result instanceof Promise) result.then(() => toast(success), fail);
    else toast(success);
  } catch (error) {
    fail(error);
  }
}

export function Toaster() {
  const items = useSyncExternalStore(
    (listener) => {
      toastListeners.add(listener);
      return () => toastListeners.delete(listener);
    },
    () => toasts,
  );
  return (
    <div aria-live="polite" className="fixed right-4 bottom-4 z-[60] print:hidden flex w-[min(360px,calc(100vw-2rem))] flex-col gap-2">
      {items.map((item) => (
        <div key={item.id} className="flex items-start gap-2 rounded-md border bg-card px-3 py-2.5 text-[13px] shadow-lg">
          {item.kind === "ok" ? (
            <CheckCircle2 className="mt-0.5 size-4 shrink-0 text-ok" aria-hidden />
          ) : (
            <CircleAlert className="mt-0.5 size-4 shrink-0 text-bad" aria-hidden />
          )}
          <span className="flex-1">{item.message}</span>
          <button type="button" aria-label="Close" onClick={() => publishToasts(toasts.filter((t) => t.id !== item.id))}>
            <X className="size-3.5 text-muted-foreground" />
          </button>
        </div>
      ))}
    </div>
  );
}

/** Shared submit state for dialog forms. */
export function useSubmit(onDone: () => void) {
  const [error, setError] = useState<string | null>(null);
  const [pending, setPending] = useState(false);
  const done = (success: string) => {
    setError(null);
    toast(success);
    onDone();
  };
  const fail = (err: unknown) => setError(err instanceof Error ? err.message : "The action could not be completed.");
  return {
    error,
    pending,
    clearError: () => setError(null),
    /** Demo commands are synchronous, live commands return a Promise; both are reported the same way. */
    submit(fn: () => unknown, success: string) {
      if (pending) return;
      try {
        const result = fn();
        if (result instanceof Promise) {
          setPending(true);
          result.then(() => done(success), fail).finally(() => setPending(false));
        } else done(success);
      } catch (err) {
        fail(err);
      }
    },
  };
}
