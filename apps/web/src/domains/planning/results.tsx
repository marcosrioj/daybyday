import { Fragment, type ReactNode } from "react";
import {
  ListPagination,
  useListPage,
  usePageSize,
  type ListName,
} from "../../shared/ui/pagination";
import { Rows, type ResultsProps } from "./rows";

// Page through the filtered results in memory. Search text stays out of URLs.
export function Results({
  items,
  open,
  today,
  name = "search",
}: ResultsProps & { name?: "search" | "today" }) {
  return (
    <Paged
      name={name}
      label={name === "today" ? "Today’s task pages" : "Search pages"}
      items={items}
    >
      {(slice) => <Rows items={slice} today={today} open={open} />}
    </Paged>
  );
}

export function Paged<T>({
  items,
  name,
  label,
  children,
}: {
  items: T[];
  name: ListName;
  label?: string;
  children: (slice: T[], page: number) => ReactNode;
}) {
  const preference = usePageSize(name);
  const { rows, page, change, target } = useListPage(items, "", preference.size);
  return (
    <section className="results" tabIndex={-1} ref={target}>
      <Fragment key={preference.size}>{children(rows, page)}</Fragment>
      <ListPagination
        label={label}
        count={rows.length}
        page={page}
        total={items.length}
        change={change}
        preference={preference}
      />
    </section>
  );
}
