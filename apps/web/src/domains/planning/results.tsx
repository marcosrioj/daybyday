import type { ReactNode } from "react";
import { ChildListPagination, ListPagination, useListPage } from "../../shared/ui/list-controls";
import { Rows, type ResultsProps } from "./rows";

// Page through the filtered results in memory. Search text stays out of URLs.
export function Results({ items, open, today }: ResultsProps) {
  return <Paged items={items}>{(slice) => <Rows items={slice} today={today} open={open} />}</Paged>;
}

export function Paged<T>({
  items,
  child,
  children,
}: {
  items: T[];
  child?: { size: number; resize: (size: number) => void };
  children: (slice: T[], page: number) => ReactNode;
}) {
  const { rows, page, pages, change, target } = useListPage(items, "", child?.size);
  return (
    <section className="results" tabIndex={-1} ref={target}>
      {children(rows, page)}
      {child ? (
        <ChildListPagination
          page={page}
          size={child.size}
          total={items.length}
          change={change}
          resize={(size) => {
            child.resize(size);
            change(1);
          }}
        />
      ) : (
        <ListPagination page={page} pages={pages} change={change} />
      )}
    </section>
  );
}
