import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input, Select, Textarea } from "@/components/ui/input";
import { ErrorNote, useSubmit } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import { cn } from "@/lib/utils";
import { t, tn } from "@/lib/i18n";

export function Modal({
  open,
  onClose,
  title,
  description,
  wide,
  children,
}: {
  open: boolean;
  onClose: () => void;
  title: string;
  description?: ReactNode;
  wide?: boolean;
  children: ReactNode;
}) {
  return (
    <Dialog.Root open={open} onOpenChange={(next) => !next && onClose()}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40 bg-black/50" />
        <Dialog.Content
          aria-describedby={description ? undefined : ""}
          className={cn(
            "fixed top-1/2 left-1/2 z-50 max-h-[calc(100dvh-2rem)] w-[calc(100vw-2rem)] -translate-x-1/2 -translate-y-1/2 overflow-y-auto rounded-lg border bg-card shadow-xl",
            wide ? "max-w-2xl" : "max-w-md",
          )}
        >
          <div className="flex items-start justify-between gap-3 border-b px-4 py-3">
            <div>
              <Dialog.Title className="text-sm font-semibold">{tn(title)}</Dialog.Title>
              {description && (
                <Dialog.Description className="mt-0.5 text-xs text-muted-foreground">{tn(description)}</Dialog.Description>
              )}
            </div>
            <Dialog.Close aria-label="Close" className="rounded p-1 hover:bg-muted">
              <X className="size-4" />
            </Dialog.Close>
          </div>
          <div className="p-4">{children}</div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}

export function ModalFooter({ onClose, submitLabel, danger }: { onClose: () => void; submitLabel: string; danger?: boolean }) {
  return (
    <div className="mt-4 flex justify-end gap-2">
      <Button variant="ghost" onClick={onClose}>
        {t("Cancel")}
      </Button>
      <Button type="submit" variant={danger ? "destructive" : "default"}>
        {t(submitLabel)}
      </Button>
    </div>
  );
}

export interface Field {
  name: string;
  label: string;
  type?: "text" | "number" | "date" | "month" | "select" | "textarea";
  options?: { value: string; label: string }[];
  required?: boolean;
  min?: number;
  step?: string;
  hint?: string;
  disabled?: boolean;
  full?: boolean;
}

export type FormValues = Record<string, string>;

/** Form dialog defined by a field list; shows business-rule errors inside the dialog. */
export function FormDialog({
  open,
  onClose,
  title,
  description,
  fields,
  initial,
  submitLabel = "Save",
  danger,
  onSubmit,
  success,
}: {
  open: boolean;
  onClose: () => void;
  title: string;
  description?: ReactNode;
  fields: Field[];
  initial?: FormValues;
  submitLabel?: string;
  danger?: boolean;
  onSubmit: (values: FormValues) => unknown;
  success: string;
}) {
  const [values, setValues] = useState<FormValues>({});
  const { error, clearError, submit } = useSubmit(onClose);

  useEffect(() => {
    if (!open) return;
    const defaults: FormValues = {};
    fields.forEach((f) => {
      defaults[f.name] = initial?.[f.name] ?? (f.type === "select" ? (f.options?.[0]?.value ?? "") : "");
    });
    setValues(defaults);
    clearError();
    // The form resets to its initial values only when the dialog opens.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submit(() => onSubmit(values), success);
  }

  return (
    <Modal open={open} onClose={onClose} title={title} description={description}>
      <form onSubmit={handleSubmit} className="space-y-3">
        <div className="grid grid-cols-2 gap-3">
          {fields.map((field) => {
            const common = {
              id: field.name,
              required: field.required,
              disabled: field.disabled,
              value: values[field.name] ?? "",
              onChange: (e: { target: { value: string } }) => setValues((v) => ({ ...v, [field.name]: e.target.value })),
            };
            const full = field.full || field.type === "textarea" || field.type === "text" || !field.type;
            return (
              <div key={field.name} className={cn("space-y-1", full && "col-span-2")}>
                <Label htmlFor={field.name} className="text-xs font-medium">
                  {t(field.label)}
                </Label>
                {field.type === "select" ? (
                  <Select {...common}>
                    {field.options?.map((o) => (
                      <option key={o.value} value={o.value}>
                        {o.label}
                      </option>
                    ))}
                  </Select>
                ) : field.type === "textarea" ? (
                  <Textarea {...common} />
                ) : (
                  <Input {...common} type={field.type ?? "text"} min={field.min} step={field.step ?? (field.type === "number" ? "any" : undefined)} />
                )}
                {field.hint && <p className="text-xs text-muted-foreground">{field.hint}</p>}
              </div>
            );
          })}
        </div>
        {error && <ErrorNote>{error}</ErrorNote>}
        <ModalFooter onClose={onClose} submitLabel={submitLabel} danger={danger} />
      </form>
    </Modal>
  );
}
