import {
  createContext,
  useContext,
  useId,
  useState,
  type PropsWithChildren,
  type ReactNode,
} from "react";
import { SlidersHorizontal, X } from "lucide-react";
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
