import { useRef, useState } from "react";
import { ChevronLeft, ChevronRight } from "lucide-react";
import { Rows, type PlanningProps } from "./rows";

const pageSize = 25;

// Page through the filtered results in memory. Search text stays out of URLs.
export function Results({ items, open, today }: PlanningProps) {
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
      <Rows items={items.slice(offset, offset + pageSize)} today={today} open={open} />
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
