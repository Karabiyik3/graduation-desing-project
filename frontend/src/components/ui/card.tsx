import type { ComponentProps, ReactNode } from "react";
import { cn } from "@/lib/utils";
import { tn } from "@/lib/i18n";

export function Card({ className, ...props }: ComponentProps<"section">) {
  return <section className={cn("rounded-lg border bg-card", className)} {...props} />;
}

export function CardHeader({
  title,
  description,
  action,
}: {
  title: ReactNode;
  description?: ReactNode;
  action?: ReactNode;
}) {
  return (
    <header className="flex flex-wrap items-start justify-between gap-2 border-b px-4 py-3">
      <div className="min-w-0">
        <h2 className="text-sm font-semibold">{tn(title)}</h2>
        {description && <p className="mt-0.5 text-xs text-muted-foreground">{tn(description)}</p>}
      </div>
      {action}
    </header>
  );
}
