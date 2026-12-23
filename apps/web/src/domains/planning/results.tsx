import { Fragment, type ReactNode } from "react";
import {
  ListPagination,
  useListPage,
  usePageSize,
  type ListName,
} from "../../shared/ui/pagination";

// Page through rows that are all loaded.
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
