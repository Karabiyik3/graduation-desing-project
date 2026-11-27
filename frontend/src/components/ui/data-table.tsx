import { useMemo, useState, type ReactNode } from "react";
import { ArrowDown, ArrowUp, ChevronLeft, ChevronRight, Search } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { EmptyState } from "@/components/ui/kit";
import { cn } from "@/lib/utils";

export interface Column<T> {
  header: string;
  cell: (row: T) => ReactNode;
  /** When set, the column header becomes sortable. */
  sort?: (row: T) => string | number;
  align?: "right";
  mono?: boolean;
  /** Hidden on narrow screens. */
  optional?: boolean;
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
  const [query, setQuery] = useState("");
  const [page, setPage] = useState(1);
  const [sort, setSort] = useState<{ index: number; dir: 1 | -1 } | null>(null);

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
      {(search || toolbar) && (
        <div className="flex flex-wrap items-center gap-2 border-b p-2.5">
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
        </div>
      )}

      {slice.length === 0 ? (
        <EmptyState title={emptyTitle} />
      ) : (
        <div className="overflow-x-auto">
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
                          {column.header}
                          {active && (sort.dir === 1 ? <ArrowUp className="size-3" /> : <ArrowDown className="size-3" />)}
                        </button>
                      ) : (
                        column.header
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
