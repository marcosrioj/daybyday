import { useRef, useState, type ReactNode } from "react";
import { ChevronLeft, ChevronRight } from "lucide-react";
import type { Entry } from "../../shared/types/contracts";
import { Rows, type ResultsProps } from "./rows";

const pageSize = 25;

// Page through the filtered results in memory. Search text stays out of URLs.
export function Results({ items, open, today }: ResultsProps) {
  return <Paged items={items}>{(slice) => <Rows items={slice} today={today} open={open} />}</Paged>;
}

export function Paged<T extends Entry>({
  items,
  children,
}: {
  items: T[];
  children: (slice: T[], page: number) => ReactNode;
}) {
  const [page, setPage] = useState(1);
  const container = useRef<HTMLDivElement>(null);
  const pages = Math.ceil(items.length / pageSize);
  const current = Math.min(page, pages);
  const offset = Math.max(0, (current - 1) * pageSize);

  function navigate(next: number) {
    setPage(next);
    container.current?.focus({ preventScroll: true });
    container.current?.scrollIntoView({ block: "start" });
  }

  return (
    <div className="results" tabIndex={-1} ref={container}>
      {children(items.slice(offset, offset + pageSize), current)}
      {pages > 1 && (
        <nav className="actions pager" aria-label="Pagination">
          <button onClick={() => navigate(current - 1)} disabled={current === 1}>
            <ChevronLeft />
            Previous
          </button>
          <span role="status">
            Page {current} of {pages}
          </span>
          <button onClick={() => navigate(current + 1)} disabled={current === pages}>
            Next
            <ChevronRight />
          </button>
        </nav>
      )}
    </div>
  );
}
