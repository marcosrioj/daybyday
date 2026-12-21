import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Hash, Tags } from "lucide-react";
import { useSession } from "../../providers/session";
import { SearchField, State } from "../../shared/ui/controls";
import { ListPagination, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { tagName, useSearchTerm } from "./filters";
import { KnowledgeActions, questionCount } from "./knowledge-actions";

type Props = { selected: string; select: (tag: string) => void };

// Every tag feature lives here: find, sort, filter the questions, and view, rename or delete.
export function TagPanel({ selected, select }: Props) {
  const { api } = useSession();
  const [input, setInput] = useState("");
  const [order, setOrder] = useState<"name" | "count">("name");
  const [page, setPage] = useState(0);
  const [open, setOpen] = useState(false);
  const preference = usePageSize("tags");
  const results = usePageTarget<HTMLDivElement>((next) => setPage(next - 1));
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
  function find(value: string) {
    setInput(value.slice(0, value.startsWith("#") ? 49 : 48));
    setPage(0);
  }
  return (
    <div className="tag-browser">
      <button
        className="tag-toggle"
        type="button"
        aria-expanded={open}
        aria-controls="question-tags"
        onClick={() => setOpen(!open)}
      >
        <Tags aria-hidden />
        {open ? "Hide tags" : "Browse tags"}
        {selected && !open && <span className="tag-toggle-value">#{selected}</span>}
      </button>
      <section
        className="panel tag-panel"
        id="question-tags"
        aria-label="Browse and manage tags"
        aria-busy={fetching}
        tabIndex={-1}
        ref={results.target}
      >
        <div className="tag-panel-head">
          <h2>
            <span className="kind-tag" data-kind="tag">
              <Tags aria-hidden />
              Tags
            </span>
          </h2>
          <div className="tag-sort" role="group" aria-label="Sort this page">
            <button type="button" aria-pressed={order === "name"} onClick={() => setOrder("name")}>
              A–Z
            </button>
            <button
              type="button"
              aria-pressed={order === "count"}
              onClick={() => setOrder("count")}
            >
              Most used
            </button>
          </div>
        </div>
        <SearchField label="Find a tag" placeholder="Find a tag" value={input} onChange={find} />
        <State pending={query.isPending} error={query.isError} retry={query.refetch}>
          {items.length ? (
            <ul className="tag-list" aria-label="Tag list">
              {items.map((item) => (
                <li key={item.id} data-selected={item.tag === selected || undefined}>
                  <button
                    type="button"
                    className="tag-pick"
                    aria-pressed={item.tag === selected}
                    aria-label={"#" + item.tag + " · " + questionCount(item.count)}
                    onClick={() => {
                      select(item.tag);
                      setOpen(false);
                    }}
                  >
                    <Hash aria-hidden />
                    <span className="tag-name">{item.tag}</span>
                    <span className="tag-count" aria-hidden>
                      {item.count}
                    </span>
                  </button>
                  <KnowledgeActions item={item} fetching={fetching} />
                </li>
              ))}
            </ul>
          ) : (
            <p role="status" className="tag-empty">
              {term
                ? "No tags found."
                : page
                  ? "No more tags."
                  : "Tags appear here when you add them to a question."}
            </p>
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
    </div>
  );
}
