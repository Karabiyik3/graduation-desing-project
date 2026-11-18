import type { ComponentProps } from "react";
import { cn } from "@/lib/utils";

const control =
  "h-9 w-full min-w-0 rounded-md border border-input bg-card px-2.5 text-[13px] placeholder:text-muted-foreground disabled:opacity-60";

export function Input({ className, ...props }: ComponentProps<"input">) {
  return <input className={cn(control, className)} {...props} />;
}

export function Select({ className, ...props }: ComponentProps<"select">) {
  return <select className={cn(control, "pr-7", className)} {...props} />;
}

export function Textarea({ className, ...props }: ComponentProps<"textarea">) {
  return <textarea className={cn(control, "h-20 py-2", className)} {...props} />;
}
