import { useState, useSyncExternalStore, type ReactNode } from "react";
import { useSearchParams } from "react-router-dom";
import { CheckCircle2, CircleAlert, Inbox, X } from "lucide-react";
import { cn } from "@/lib/utils";

/* Sayfa başlığı */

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
          <h1 className="text-xl font-semibold tracking-tight">{title}</h1>
          {description && <p className="mt-0.5 max-w-2xl text-[13px] text-muted-foreground">{description}</p>}
        </div>
        {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
      </div>
    </div>
  );
}

/* Durum rozeti: renk tek başına anlam taşımaz, etiket her zaman görünür. */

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
  Succeeded: "ok",
  Measured: "ok",
  Estimated: "warn",
  Unknown: "neutral",
  Posted: "ok",
  "Reversed": "neutral",
  "Reversal": "info",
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
      {STATUS_LABELS[status] ?? status}
    </Badge>
  );
}

/* Sekmeler: seçili sekme adreste tutulur. */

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
          {tab.label}
          {tab.count !== undefined && <span className="num rounded bg-muted px-1 text-[11px]">{tab.count}</span>}
        </button>
      ))}
    </div>
  );
}

/* Özet değer */

export function Stat({
  label,
  value,
  hint,
  tone,
}: {
  label: string;
  value: ReactNode;
  hint?: ReactNode;
  tone?: "warn" | "bad";
}) {
  return (
    <div className="rounded-lg border bg-card px-4 py-3">
      <p className="text-xs text-muted-foreground">{label}</p>
      <p className="num mt-1 truncate text-xl font-medium">{value}</p>
      {hint && (
        <p className={cn("mt-0.5 text-xs text-muted-foreground", tone === "warn" && "text-warn", tone === "bad" && "text-bad")}>
          {hint}
        </p>
      )}
    </div>
  );
}

export function StatGrid({ children }: { children: ReactNode }) {
  return <div className="mb-5 grid grid-cols-2 gap-3 lg:grid-cols-4">{children}</div>;
}

export function EmptyState({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="flex flex-col items-center px-4 py-10 text-center">
      <Inbox className="mb-2 size-5 text-muted-foreground" aria-hidden />
      <p className="text-[13px] font-medium">{title}</p>
      {children && <p className="mt-1 max-w-sm text-xs text-muted-foreground">{children}</p>}
    </div>
  );
}

export function DefinitionList({ items }: { items: [string, ReactNode][] }) {
  return (
    <dl className="grid grid-cols-2 gap-x-4 gap-y-3 p-4 sm:grid-cols-4">
      {items.map(([label, value]) => (
        <div key={label} className="min-w-0">
          <dt className="text-xs text-muted-foreground">{label}</dt>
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

/* Bildirim */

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

/** Tek tıklık işlemler için: başarıyı ve iş kuralı hatasını bildirir. */
export function attempt(fn: () => unknown, success: string) {
  try {
    fn();
    toast(success);
  } catch (error) {
    toast(error instanceof Error ? error.message : "The operation could not be completed.", "error");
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
    <div aria-live="polite" className="fixed right-4 bottom-4 z-[60] flex w-[min(360px,calc(100vw-2rem))] flex-col gap-2">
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

/** Dialog formları için ortak gönderim durumu. */
export function useSubmit(onDone: () => void) {
  const [error, setError] = useState<string | null>(null);
  return {
    error,
    clearError: () => setError(null),
    submit(fn: () => unknown, success: string) {
      try {
        fn();
        setError(null);
        toast(success);
        onDone();
      } catch (err) {
        setError(err instanceof Error ? err.message : "The operation could not be completed.");
      }
    },
  };
}
