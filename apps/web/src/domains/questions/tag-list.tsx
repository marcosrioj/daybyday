import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Hash, RefreshCw, Tags } from "lucide-react";
import { useSession } from "../../providers/session";
import { ListLayout } from "../../shared/layout/page-layouts";
import { IconButton, SearchField, State } from "../../shared/ui/controls";
import {
  ListFilterField,
  ListFilters,
  ListResultSummary,
  ListRow,
  ListTable,
} from "../../shared/ui/list-controls";
import { ListPagination, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { RouteLink } from "../../shared/ui/route-link";
import { tagName, useSearchTerm } from "./filters";
import { KnowledgeActions } from "./knowledge-actions";

export default function TagList() {
  const { api } = useSession();
  const [input, setInput] = useState("");
  const [order, setOrder] = useState("name");
  const [page, setPage] = useState(0);
  const results = usePageTarget((next) => setPage(next - 1));
  const preference = usePageSize("tagList");
  const term = tagName(input);
  const search = useSearchTerm(term);
  const params = { search, limit: preference.size, offset: page * preference.size };
  const query = useQuery({
    queryKey: ["question-tags", params],
    queryFn: ({ signal }) => api.questionTags(params, signal),
    enabled: term === search,
    refetchInterval: 15_000,
    gcTime: 60_000,
    staleTime: 0,
  });
  const fetching = query.isFetching || term !== search;
  const items = [...(query.data?.items ?? [])];
  if (page && query.isSuccess && !items.length) setPage(page - 1);
  if (order === "count") items.sort((a, b) => Number(b.count) - Number(a.count));
  function change(value: string) {
    setInput(value.slice(0, value.startsWith("#") ? 49 : 48));
    setPage(0);
  }
  return (
    <ListLayout
      filters={
        <ListFilters
          query={input}
          count={Number(order !== "name")}
          fetching={fetching}
          clearLabel="Clear filters"
          clear={() => {
            change("");
            setOrder("name");
          }}
          search={
            <SearchField
              label="Search tags"
              placeholder="Search tags"
              value={input}
              onChange={change}
            />
          }
        >
          <ListFilterField label="Sort this page">
            <select
              aria-label="Sort this page"
              value={order}
              onChange={(e) => setOrder(e.target.value)}
            >
              <option value="name">A–Z</option>
              <option value="count">Most questions first</option>
            </select>
          </ListFilterField>
        </ListFilters>
      }
    >
      <section className="panel list-results" tabIndex={-1} ref={results.target}>
        <ListResultSummary items={[{ label: "On this page", value: items.length }]}>
          <IconButton label="Refresh tags" disabled={fetching} onClick={() => void query.refetch()}>
            <RefreshCw />
          </IconButton>
        </ListResultSummary>
        <State pending={query.isPending} error={query.isError} retry={query.refetch}>
          {!items.length ? (
            <div role="status" className="question-empty">
              <Tags aria-hidden />
              <h3>{term ? "No matching tags" : "No tags yet"}</h3>
              {term ? (
                <p>Try another name or clear the filters.</p>
              ) : (
                <p>
                  To create a tag, add it to a{" "}
                  <RouteLink page="questions" path={["new"]} className="record-link">
                    new question
                  </RouteLink>{" "}
                  or edit an existing question.
                </p>
              )}
            </div>
          ) : (
            <ListTable
              className="tags-table"
              label="Tags"
              columns={["Tag", "Linked questions", "Actions"]}
            >
              {items.map((item) => (
                <ListRow
                  key={item.id}
                  cells={[
                    <div className="list-identity">
                      <RouteLink
                        page="tags"
                        path={["view", item.id]}
                        className="record-title"
                        aria-label={item.tag}
                      >
                        <Hash aria-hidden />
                        <strong>{item.tag}</strong>
                      </RouteLink>
                    </div>,
                    <span>{item.count}</span>,
                    <KnowledgeActions item={item} fetching={fetching} />,
                  ]}
                />
              ))}
            </ListTable>
          )}
          <ListPagination
            label="Tag pages"
            page={page + 1}
            preference={preference}
            count={items.length}
            more={!!query.data?.hasMore}
            change={results.navigate}
          />
        </State>
      </section>
    </ListLayout>
  );
}
