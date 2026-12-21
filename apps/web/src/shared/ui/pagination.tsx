import { useRef, useState, type CSSProperties } from "react";
import { ChevronFirst, ChevronLast, ChevronLeft, ChevronRight } from "lucide-react";
import "../../css/pagination.css";

const defaults = {
  calendar: 25,
  schedules: 5,
  search: 25,
  questions: 25,
  tags: 10,
  linkedQuestions: 5,
  activity: 25,
  history: 25,
  record: 5,
  backups: 10,
};
export type ListName = keyof typeof defaults;

// Only persist a numeric preference under a fixed key. Never store the search or record IDs.
export function usePageSize(name: ListName) {
  const key = "dbd.rows." + name;
  const options =
    name === "activity" || name === "history" || name === "record"
      ? [5, 10, 25, 50] // Read one extra row within the API limit to detect the next page.
      : name === "schedules"
        ? [5, 10, 20, 25, 50, 100]
        : [5, 10, 25, 50, 100];
  const [size, setSize] = useState(() => {
    try {
      const saved = Number(localStorage.getItem(key));
      if (options.includes(saved)) return saved;
    } catch {
      // Use the default when storage is unavailable.
    }
    return defaults[name];
  });
  function resize(next: number) {
    if (!options.includes(next)) return;
    setSize(next);
    try {
      localStorage.setItem(key, String(next));
    } catch {
      // The new size still applies in this view.
    }
  }
  return { size, options, resize };
}

export function usePageTarget<T extends HTMLElement = HTMLElement>(change: (page: number) => void) {
  const target = useRef<T>(null);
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
  return { rows, page, target, change: navigate };
}

type Props = {
  label?: string;
  page: number;
  count: number;
  change: (page: number) => void;
  preference: ReturnType<typeof usePageSize>;
  disabled?: boolean;
} & ({ total: number; more?: never } | { total?: never; more: boolean });

export function ListPagination({
  label = "Pagination",
  page,
  count,
  total,
  more,
  change,
  preference: { size, options, resize },
  disabled,
}: Props) {
  const pages = total === undefined ? undefined : Math.ceil(total / size);
  const next = pages === undefined ? more : page < pages;
  if (page === 1 && !next && count <= options[0]) return null;
  const start = (page - 1) * size;
  // The last page is known from a total, or once a server page reports nothing after it. Until
  // then a partial response only confirms the page that follows, so the count is a minimum.
  const last = pages ?? (next ? undefined : page);
  const known = last ?? page + 1;
  const first = Math.max(1, Math.min(page - 2, known - 4));
  const numbers = Array.from({ length: Math.min(5, known) }, (_, i) => first + i);
  const progress = Math.round((page / known) * 100);
  return (
    <div className="pager">
      <nav className="list-pagination" aria-label={label}>
        <div className="page-info">
          <span
            role="status"
            className="page-now"
            title={
              last === undefined
                ? "At least " + known + " pages. The end is not known yet."
                : undefined
            }
          >
            Page {page} of {known}
            {last === undefined && "+"}
          </span>
          {count > 0 && (
            <span className="page-range">
              {start + 1}–{start + count}
              {total !== undefined && " of " + total}
            </span>
          )}
          {known > 1 && (
            <span
              className="page-track"
              aria-hidden
              data-open={last === undefined || undefined}
              style={{ "--progress": progress + "%" } as CSSProperties}
            />
          )}
        </div>
        {known > 1 && (
          <div className="page-buttons">
            <button
              type="button"
              className="page-first"
              aria-label="First page"
              title="First page"
              disabled={disabled || page === 1}
              onClick={() => change(1)}
            >
              <ChevronFirst aria-hidden />
            </button>
            <button
              type="button"
              className="page-prev"
              aria-label="Previous"
              title="Previous page"
              disabled={disabled || page === 1}
              onClick={() => change(page - 1)}
            >
              <ChevronLeft aria-hidden />
              <span aria-hidden>Previous</span>
            </button>
            {numbers.map((number) => (
              <button
                type="button"
                key={number}
                className="page-number"
                aria-label={"Page " + number}
                aria-current={page === number ? "page" : undefined}
                disabled={disabled}
                onClick={() => change(number)}
              >
                {number}
              </button>
            ))}
            <button
              type="button"
              className="page-next"
              aria-label="Next"
              title="Next page"
              disabled={disabled || !next}
              onClick={() => change(page + 1)}
            >
              <span aria-hidden>Next</span>
              <ChevronRight aria-hidden />
            </button>
            {pages !== undefined && (
              <button
                type="button"
                className="page-last"
                aria-label="Last page"
                title="Last page"
                disabled={disabled || !next}
                onClick={() => change(pages)}
              >
                <ChevronLast aria-hidden />
              </button>
            )}
          </div>
        )}
        <label className="page-size">
          Rows per page
          <select
            disabled={disabled}
            value={size}
            onChange={(event) => {
              resize(Number(event.target.value));
              change(1);
            }}
          >
            {options.map((value) => (
              <option key={value}>{value}</option>
            ))}
          </select>
        </label>
        {pages !== undefined && pages > 5 && (
          <form
            key={page + "-" + pages}
            className="page-jump"
            onSubmit={(event) => {
              event.preventDefault();
              const dest = Number(new FormData(event.currentTarget).get("page"));
              if (Number.isInteger(dest) && dest >= 1 && dest <= pages) change(dest);
            }}
          >
            <input
              aria-label="Go to page"
              disabled={disabled}
              name="page"
              type="number"
              min={1}
              max={pages}
              defaultValue={page}
              required
            />
            <button disabled={disabled} type="submit">
              Go
            </button>
          </form>
        )}
      </nav>
    </div>
  );
}
