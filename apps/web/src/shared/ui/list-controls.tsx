import { useId, useState, type PropsWithChildren, type ReactNode } from "react";
import { SlidersHorizontal, X } from "lucide-react";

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
