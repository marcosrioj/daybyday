import {
  createContext,
  useContext,
  useId,
  useRef,
  useState,
  type PropsWithChildren,
  type ReactNode,
} from "react";
import { ChevronLeft, ChevronRight, SlidersHorizontal, X } from "lucide-react";
import { Hint } from "./controls";

type FilterProps = PropsWithChildren<{
  search: ReactNode;
  query: string;
  count: number;
  clear: () => void;
  fetching: boolean;
  clearLabel?: string;
}>;

export function ListFilters({
  search,
  query,
  count,
  clear,
  fetching,
  clearLabel,
  children,
}: FilterProps) {
  const [expanded, setExpanded] = useState(false);
  const id = useId();
  const active = count + Number(!!query.trim());
  return (
    <div className="list-filters" aria-busy={fetching}>
      {fetching && <div className="filter-loading" role="status" aria-label="Refreshing results" />}
      <div className="list-search">
        {search}
        <div className="list-filter-actions">
          {active > 0 && (
            <button
              type="button"
              onClick={clear}
              aria-label={clearLabel ?? "Clear (" + active + ")"}
            >
              <X aria-hidden /> Clear filters <span className="filter-count">{active}</span>
            </button>
          )}
          <button
            type="button"
            aria-label="Filters"
            aria-expanded={expanded}
            aria-controls={id}
            aria-describedby={count ? id + "-count" : undefined}
            data-active={count > 0 || undefined}
            onClick={() => setExpanded(!expanded)}
          >
            <SlidersHorizontal aria-hidden /> Filters
            {count > 0 && (
              <span id={id + "-count"} className="filter-count">
                {count}
                <span className="sr-only"> active</span>
              </span>
            )}
          </button>
        </div>
      </div>
      <div id={id} hidden={!expanded} className="list-filter-fields">
        {children}
      </div>
    </div>
  );
}

export function ListFilterField({ label, children }: PropsWithChildren<{ label: string }>) {
  return (
    <label className="list-field">
      <span>{label}</span>
      {children}
    </label>
  );
}

type Metric = { label: string; value: ReactNode; description?: string };
export function ListResultSummary({ items, children }: PropsWithChildren<{ items: Metric[] }>) {
  return (
    <div className="list-toolbar">
      <dl className="result-summary" aria-label="Result summary">
        {items.map(({ label, value, description }) => (
          <div key={label}>
            <dt>
              {label}
              {description && <Hint label={label}>{description}</Hint>}
            </dt>
            <dd>{value}</dd>
          </div>
        ))}
      </dl>
      {children && <div className="actions">{children}</div>}
    </div>
  );
}

// A single set of rows keeps selection, focus and pending actions intact across breakpoints.
const Headers = createContext<string[]>([]);
export function ListTable({
  label,
  columns,
  className,
  children,
}: PropsWithChildren<{
  label: string;
  columns: string[];
  className: string;
}>) {
  return (
    <div className={"list-table " + className}>
      <div className="list-head" aria-hidden>
        {columns.map((column) => (
          <span key={column}>{column}</span>
        ))}
      </div>
      <Headers.Provider value={columns}>
        <ul aria-label={label}>{children}</ul>
      </Headers.Provider>
    </div>
  );
}

export function ListRow({
  cells,
  selected,
  open,
}: {
  cells: ReactNode[];
  selected?: boolean;
  open?: () => void;
}) {
  const headers = useContext(Headers);
  const Cell = open ? "span" : "div";
  const fields = cells.map((cell, i) => (
    <Cell
      className={headers[i] === "Actions" ? "list-cell list-actions" : "list-cell"}
      key={headers[i]}
    >
      <span className="cell-label">{headers[i]}</span>
      {cell}
    </Cell>
  ));
  return (
    <li data-selected={selected || undefined}>
      {open ? (
        <button className="list-row" onClick={open}>
          {fields}
        </button>
      ) : (
        <div className="list-row">{fields}</div>
      )}
    </li>
  );
}

export function usePageTarget(change: (page: number) => void) {
  const target = useRef<HTMLElement>(null);
  function navigate(page: number) {
    change(page);
    target.current?.focus({ preventScroll: true });
    target.current?.scrollIntoView({ block: "start" });
  }
  return { target, navigate };
}

export function useListPage<T>(items: T[], scope: string, size = 25) {
  const [state, setState] = useState({ scope, page: 1 });
  const pages = Math.max(1, Math.ceil(items.length / size));
  const page = scope === state.scope ? Math.min(state.page, pages) : 1;
  if (scope !== state.scope || page !== state.page) setState({ scope, page });
  const start = (page - 1) * size;
  const rows = items.slice(start, start + size);
  const { target, navigate } = usePageTarget((next) => setState({ scope, page: next }));
  return { rows, pages, page, target, change: navigate };
}

export function ListPagination({
  label = "Pagination",
  page,
  pages,
  more,
  change,
  children,
}: {
  label?: string;
  page: number;
  pages?: number;
  more?: boolean;
  change: (page: number) => void;
  children?: ReactNode;
}) {
  const next = pages === undefined ? more : page < pages;
  if (!next && page === 1 && !children) return null;
  // Server lists expose only "hasMore". Never infer a last page from a partial response.
  const numbers = pages
    ? Array.from(new Set([1, page - 1, page, page + 1, pages])).filter((n) => n > 0 && n <= pages)
    : [];
  return (
    <nav className="list-pagination" aria-label={label}>
      <span role="status">
        Page {page}
        {pages !== undefined && " of " + pages}
      </span>
      <div className="actions">
        {children}
        <button aria-label="Previous" onClick={() => change(page - 1)} disabled={page <= 1}>
          <ChevronLeft aria-hidden />
        </button>
        {numbers.map((number, index) => (
          <span key={number}>
            {number - numbers[index - 1] > 1 && <span aria-hidden>…</span>}
            <button
              aria-label={"Page " + number}
              aria-current={page === number ? "page" : undefined}
              onClick={() => change(number)}
            >
              {number}
            </button>
          </span>
        ))}
        <button aria-label="Next" onClick={() => change(page + 1)} disabled={!next}>
          <ChevronRight aria-hidden />
        </button>
      </div>
    </nav>
  );
}

const childSizes = [5, 10, 20];

export function ChildListPagination({
  page,
  size,
  total,
  change,
  resize,
}: {
  page: number;
  size: number;
  total: number;
  change: (page: number) => void;
  resize: (size: number) => void;
}) {
  if (total <= childSizes[0]) return null;
  return (
    <ListPagination page={page} pages={Math.ceil(total / size)} change={change}>
      <select
        aria-label="Rows per page"
        value={size}
        onChange={(event) => resize(Number(event.target.value))}
      >
        {childSizes.map((value) => (
          <option key={value} value={value}>
            {value}
          </option>
        ))}
      </select>
    </ListPagination>
  );
}
