import { isValidElement, useMemo, useState, type ReactNode } from "react";
import { ArrowDown, ArrowUp, ChevronLeft, ChevronRight, Download, Search, Sheet } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { EmptyState, attempt } from "@/components/ui/kit";
import { api } from "@/lib/api";
import { useIntegrations } from "@/lib/integrations";
import { cn } from "@/lib/utils";
import { t } from "@/lib/i18n";

export interface Column<T> {
  header: string;
  cell: (row: T) => ReactNode;
  /** When set, the column header becomes sortable. */
  sort?: (row: T) => string | number;
  align?: "right";
  mono?: boolean;
  /** Hidden on narrow screens. */
  optional?: boolean;
  /** Plain value for CSV export when the cell renders markup. */
  text?: (row: T) => string | number;
}

/** Text of simple cells: strings, numbers, a status badge, or an element whose children are plain text. */
function plain(node: ReactNode): string | number | undefined {
  if (typeof node === "string" || typeof node === "number") return node;
  if (!isValidElement(node)) return undefined;
  const props = node.props as { status?: unknown; children?: ReactNode };
  if (typeof props.status === "string") return props.status;
  if (Array.isArray(props.children)) {
    const parts = props.children.map(plain).filter((x) => x !== undefined);
    return parts.length ? parts.join(" ") : undefined;
  }
  return plain(props.children);
}

function cellText<T>(column: Column<T>, row: T): string {
  return String(column.text?.(row) ?? plain(column.cell(row)) ?? column.sort?.(row) ?? "");
}

const exportable = <T,>(columns: Column<T>[]) => columns.filter((c) => c.header && c.header !== "Actions" && c.header !== "Calendar");

/** Sends the visible rows to a new Google Sheet owned by the server's Google account and opens it. */
function exportSheet<T>(name: string, columns: Column<T>[], rows: T[]) {
  const used = exportable(columns);
  const tab = window.open("about:blank", "_blank");
  attempt(
    () =>
      api.post<{ url: string }>("/v1/integrations/google-sheets", { title: `${name} · ${new Date().toLocaleDateString("en-GB")}`, rows: [used.map((c) => c.header), ...rows.map((row) => used.map((c) => cellText(c, row)))] })
        .then(({ url }) => { if (tab) tab.location.href = url; else window.open(url, "_blank", "noopener"); })
        .catch((error: unknown) => { tab?.close(); throw error; }),
    "Google Sheet created.",
  );
}

function csvValue<T>(column: Column<T>, row: T): string {
  const text = cellText(column, row);
  return /[",\n;]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

/** Downloads the filtered, sorted rows (all pages) as UTF-8 CSV that Excel opens directly. */
function exportCsv<T>(name: string, columns: Column<T>[], rows: T[]) {
  const used = exportable(columns);
  const header = used.map((c) => c.header);
  const body = rows.map((row) => used.map((c) => csvValue(c, row)).join(","));
  const blob = new Blob(["\uFEFF" + [header.join(","), ...body].join("\r\n")], { type: "text/csv;charset=utf-8" });
  const url = URL.createObjectURL(blob);
  const link = Object.assign(document.createElement("a"), { href: url, download: `${name.toLowerCase().replace(/[^a-z0-9]+/g, "-")}.csv` });
  link.click();
  URL.revokeObjectURL(url);
}

export function DataTable<T>({
  columns,
  rows,
  rowKey,
  onRowClick,
  search,
  searchPlaceholder = "Search",
  toolbar,
  pageSize = 12,
  emptyTitle = "No records found",
  caption,
}: {
  columns: Column<T>[];
  rows: T[];
  rowKey: (row: T) => string;
  onRowClick?: (row: T) => void;
  search?: (row: T) => string;
  searchPlaceholder?: string;
  toolbar?: ReactNode;
  pageSize?: number;
  emptyTitle?: string;
  caption: string;
}) {
  const integrations = useIntegrations();
  // Search text and sort order are kept per table in this browser.
  const storeKey = `erp.table.${caption}`;
  const saved = useMemo(() => {
    try { return JSON.parse(localStorage.getItem(storeKey) ?? "{}") as { query?: string; sort?: { index: number; dir: 1 | -1 } | null }; } catch { return {}; }
  }, [storeKey]);
  const [query, setQueryState] = useState(saved.query ?? "");
  const [page, setPage] = useState(1);
  const [sort, setSortState] = useState<{ index: number; dir: 1 | -1 } | null>(saved.sort && saved.sort.index < columns.length ? saved.sort : null);
  const persist = (next: { query: string; sort: typeof sort }) => {
    try { localStorage.setItem(storeKey, JSON.stringify(next)); } catch { /* storage full or blocked */ }
  };
  const setQuery = (value: string) => { setQueryState(value); persist({ query: value, sort }); };
  const setSort = (value: typeof sort) => { setSortState(value); persist({ query, sort: value }); };

  const visible = useMemo(() => {
    const needle = query.trim().toLocaleLowerCase("en");
    const filtered = needle && search ? rows.filter((r) => search(r).toLocaleLowerCase("en").includes(needle)) : rows;
    const sorter = sort ? columns[sort.index].sort : undefined;
    if (!sort || !sorter) return filtered;
    return [...filtered].sort((a, b) => {
      const [x, y] = [sorter(a), sorter(b)];
      const result = typeof x === "number" && typeof y === "number" ? x - y : String(x).localeCompare(String(y), "en");
      return result * sort.dir;
    });
  }, [rows, query, search, sort, columns]);

  const pages = Math.max(1, Math.ceil(visible.length / pageSize));
  const current = Math.min(page, pages);
  const slice = visible.slice((current - 1) * pageSize, current * pageSize);

  return (
    <div>
      {(search || toolbar || rows.length > 0) && (
        <div className={cn("flex flex-wrap items-center gap-2 border-b print:hidden", search || toolbar ? "p-2.5" : "px-2.5 py-1")}>
          {search && (
            <div className="relative w-full sm:w-64">
              <Search className="absolute top-2.5 left-2.5 size-4 text-muted-foreground" aria-hidden />
              <Input
                aria-label={searchPlaceholder}
                className="pl-8"
                placeholder={searchPlaceholder}
                value={query}
                onChange={(e) => {
                  setQuery(e.target.value);
                  setPage(1);
                }}
              />
            </div>
          )}
          {toolbar}
          {visible.length > 0 && (
            <div className="ml-auto flex gap-1">
              {integrations?.google && (
                <Button variant="ghost" size="sm" onClick={() => exportSheet(caption, columns, visible)}>
                  <Sheet />
                  Google Sheets
                </Button>
              )}
              <Button variant="ghost" size="sm" onClick={() => exportCsv(caption, columns, visible)}>
                <Download />
                Export CSV
              </Button>
            </div>
          )}
        </div>
      )}

      {slice.length === 0 ? (
        <EmptyState title={t(emptyTitle)} />
      ) : (
        <>
        <ul className="divide-y md:hidden print:hidden" aria-label={caption}>
          {slice.map((row) => (
            <li
              key={rowKey(row)}
              tabIndex={onRowClick ? 0 : undefined}
              onClick={onRowClick ? () => onRowClick(row) : undefined}
              onKeyDown={onRowClick ? (e) => { if (e.key === "Enter") onRowClick(row); } : undefined}
              className={cn("space-y-1 px-3 py-2.5 text-[13px]", onRowClick && "cursor-pointer active:bg-muted/60")}
            >
              {columns.map((column, index) => (
                <div key={column.header} className={cn("flex items-baseline justify-between gap-3", index === 0 && "font-medium")}>
                  {index > 0 && column.header && <span className="shrink-0 text-xs text-muted-foreground">{t(column.header)}</span>}
                  <span className={cn("min-w-0 text-right break-words", index === 0 && "text-left", column.mono && "num")}>{column.cell(row)}</span>
                </div>
              ))}
            </li>
          ))}
        </ul>
        <div className="hidden overflow-x-auto md:block print:block">
          <table className="w-full border-collapse text-[13px]">
            <caption className="sr-only">{caption}</caption>
            <thead>
              <tr className="border-b text-left text-xs text-muted-foreground">
                {columns.map((column, index) => {
                  const active = sort?.index === index;
                  const cls = cn("px-3 py-2 font-medium whitespace-nowrap", column.align === "right" && "text-right", column.optional && "hidden md:table-cell");
                  return (
                    <th key={column.header} scope="col" className={cls} aria-sort={active ? (sort.dir === 1 ? "ascending" : "descending") : undefined}>
                      {column.sort ? (
                        <button
                          type="button"
                          className="inline-flex items-center gap-1 hover:text-foreground"
                          onClick={() => setSort(active && sort.dir === -1 ? null : { index, dir: active ? -1 : 1 })}
                        >
                          {t(column.header)}
                          {active && (sort.dir === 1 ? <ArrowUp className="size-3" /> : <ArrowDown className="size-3" />)}
                        </button>
                      ) : (
                        t(column.header)
                      )}
                    </th>
                  );
                })}
              </tr>
            </thead>
            <tbody>
              {slice.map((row) => (
                <tr
                  key={rowKey(row)}
                  tabIndex={onRowClick ? 0 : undefined}
                  onClick={onRowClick ? () => onRowClick(row) : undefined}
                  onKeyDown={
                    onRowClick
                      ? (e) => {
                          if (e.key === "Enter") onRowClick(row);
                        }
                      : undefined
                  }
                  className={cn("border-b last:border-b-0", onRowClick && "cursor-pointer hover:bg-muted/60")}
                >
                  {columns.map((column) => (
                    <td
                      key={column.header}
                      className={cn(
                        "px-3 py-2",
                        column.align === "right" && "text-right whitespace-nowrap",
                        column.mono && "num whitespace-nowrap",
                        column.optional && "hidden md:table-cell",
                      )}
                    >
                      {column.cell(row)}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        </>
      )}

      {pages > 1 && (
        <div className="flex items-center justify-between border-t px-3 py-2 text-xs text-muted-foreground">
          <span>
            {visible.length} records · Page {current}/{pages}
          </span>
          <div className="flex gap-1">
            <Button aria-label="Previous page" variant="outline" size="sm" disabled={current === 1} onClick={() => setPage(current - 1)}>
              <ChevronLeft />
            </Button>
            <Button aria-label="Next page" variant="outline" size="sm" disabled={current === pages} onClick={() => setPage(current + 1)}>
              <ChevronRight />
            </Button>
          </div>
        </div>
      )}
    </div>
  );
}
