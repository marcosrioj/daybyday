import {
  ListFilters,
  ListFilterField,
  ListTable,
  ListResultSummary,
  ListRow,
} from "../../shared/ui/list-controls";
import { ListPagination, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ListFilter, MessagesSquare, Plus, RefreshCw, Tags, X } from "lucide-react";
import { useRoute, useReviewRoute } from "../../shared/lib/route";
import { useSession } from "../../providers/session";
import { Revision } from "./revision";
import { ListLayout } from "../../shared/layout/page-layouts";
import { IconButton, State } from "../../shared/ui/controls";
import { RowCheck, SelectionBar, useRowSelection } from "../../shared/ui/selection";
import type { Question } from "../../shared/types/contracts";
import { QuestionTags, TagDirectory } from "./tags";
import { questionSearch, useSearchTerm } from "./filters";
import { useTagFilter } from "./tag-filter";
import { TagLookup } from "./tag-lookup";
import { QuestionEditor } from "./editor";
import { RouteLink } from "../../shared/ui/route-link";
import { KnowledgeActions } from "./knowledge-actions";
import { BulkTags } from "./bulk-tags";

const initial = { search: "", tag: "", unanswered: false };
export function QuestionsPage({ search: initialSearch = "" }: { search?: string }) {
  const { api } = useSession();
  const cache = useQueryClient();
  const { tag, select } = useTagFilter();
  const [fields, setFields] = useState({ search: initialSearch, unanswered: false });
  const filters = { ...fields, tag };
  const preference = usePageSize("questions");
  const limit = preference.size;
  const [page, setPage] = useState(0);
  const {
    path: [action],
    navigate,
  } = useRoute();
  const [tagging, setTagging] = useReviewRoute<Question[]>("tags");
  const [order, setOrder] = useState("latest");
  const { target: results, navigate: changePage } = usePageTarget<HTMLHeadingElement>(setPage);
  const completion = questionSearch(filters.search);
  const search = useSearchTerm(completion?.prefix ?? filters.search);
  const params = { ...filters, search, offset: limit * page, limit };
  const query = useQuery({
    queryKey: ["questions", params],
    queryFn: ({ signal }) => api.questions(params, signal),
    gcTime: 60_000,
    staleTime: 0,
    refetchInterval: 15_000,
  });
  const items = [...(query.data?.items ?? [])];
  if (page && query.isSuccess && !items.length) setPage(page - 1);
  if (order === "name") items.sort((a, b) => a.question.localeCompare(b.question, "en-CA"));
  if (order === "unanswered") items.sort((a, b) => Number(!!a.answer) - Number(!!b.answer));
  const typing = search !== (completion?.prefix ?? filters.search).trim();
  const selection = useRowSelection(
    typing || query.isError ? [] : items,
    JSON.stringify([filters, page, limit, order]),
    (row) => row.id + ":" + row.version,
    25,
  );
  const filtered = !!(filters.search || filters.tag || filters.unanswered);
  function change(update: Partial<typeof initial>) {
    const { tag, ...rest } = update;
    if (tag !== undefined) select(tag);
    setFields({ ...fields, ...rest });
    setPage(0);
  }
  function selectTag(tag: string) {
    change({ tag: filters.tag === tag ? "" : tag });
    results.current?.focus();
  }
  function close() {
    navigate([], true);
  }
  function created(tags: string[]) {
    change({ ...initial, tag: tags.includes(filters.tag) ? filters.tag : "" });
    close();
  }
  return (
    <ListLayout
      filters={
        <ListFilters
          query={filters.search}
          count={[filters.tag, filters.unanswered, order !== "latest"].filter(Boolean).length}
          clearLabel="Clear filters"
          clear={() => {
            change(initial);
            setOrder("latest");
          }}
          fetching={query.isFetching || typing}
          search={
            <TagLookup
              mode="search"
              label="Search questions and answers"
              placeholder="Questions, answers or #tags"
              term={completion?.term}
              select={(tag) => change({ tag, search: completion?.prefix ?? "" })}
              selected={filters.tag}
              value={filters.search}
              onChange={(value) => change({ search: value.slice(0, 100) })}
            />
          }
        >
          <ListFilterField label="Sort this page">
            <select
              aria-label="Sort this page"
              value={order}
              onChange={(e) => setOrder(e.target.value)}
            >
              <option value="latest">Recently updated</option>
              <option value="name">A–Z on this page</option>
              <option value="unanswered">Unanswered first</option>
            </select>
          </ListFilterField>
          <button
            aria-pressed={filters.unanswered}
            onClick={() => change({ unanswered: !filters.unanswered })}
          >
            <ListFilter aria-hidden /> Unanswered
          </button>
        </ListFilters>
      }
    >
      <div className="question-browser">
        <TagDirectory selected={filters.tag} select={selectTag} />
        <section className="panel question-results list-results" aria-labelledby="question-results">
          <h2 className="sr-only" id="question-results" tabIndex={-1} ref={results}>
            Questions and answers
          </h2>
          <ListResultSummary
            items={[
              { label: "On this page", value: items.length },
              {
                label: "Unanswered",
                value: items.filter((row) => !row.answer).length,
                description: "Questions on this page that still need an answer.",
              },
            ]}
          >
            {filters.tag && (
              <button
                className="selected-tag"
                onClick={() => change({ tag: "" })}
                aria-label={"Remove filter " + filters.tag}
              >
                #{filters.tag} <X aria-hidden />
              </button>
            )}
            <IconButton
              label="Refresh questions"
              disabled={query.isFetching}
              onClick={() => {
                void query.refetch();
                void cache.invalidateQueries({ queryKey: ["question-tags"] });
              }}
            >
              <RefreshCw />
            </IconButton>
            <button className="primary" onClick={() => navigate(["new"])}>
              <Plus aria-hidden />
              New question
            </button>
          </ListResultSummary>
          <State pending={query.isPending} error={query.isError} retry={query.refetch}>
            {!!items.length && (
              <div className="question-selection">
                <SelectionBar selection={selection} label="Select this page">
                  <button onClick={() => setTagging(selection.selected)}>
                    <Tags aria-hidden />
                    Edit tags
                  </button>
                </SelectionBar>
              </div>
            )}
            {!items.length && (
              <div role="status" className="question-empty">
                <MessagesSquare aria-hidden />
                <h3>
                  {filtered || page ? "No matching questions" : "What should an assistant know?"}
                </h3>
                <p>
                  {filtered || page
                    ? "Try a different search or clear the filters."
                    : "Start with a question like “When should I schedule meetings?” Add an answer now or leave it open for later."}
                </p>
              </div>
            )}
            {!!items.length && (
              <ListTable
                label="Questions and answers"
                className="questions-table question-list"
                columns={["Question", "Tags", "Last update", "Actions"]}
              >
                {items.map((item) => (
                  <ListRow
                    key={item.id}
                    selected={selection.has(item)}
                    cells={[
                      <div className="list-identity">
                        <RowCheck
                          label={"Select " + item.question}
                          checked={selection.has(item)}
                          disabled={typing || (selection.full && !selection.has(item))}
                          onChange={() => selection.toggle(item)}
                        />
                        <RouteLink
                          className="record-title question-link"
                          page="questions"
                          path={["view", item.id]}
                          aria-label={item.question}
                          aria-describedby={"preview-" + item.id}
                        >
                          <strong>{item.question}</strong>
                          {item.answer ? (
                            <span className="question-preview" id={"preview-" + item.id}>
                              {item.answer}
                            </span>
                          ) : (
                            <span className="badge amber" id={"preview-" + item.id}>
                              Unanswered
                            </span>
                          )}
                        </RouteLink>
                      </div>,
                      item.tags.length ? (
                        <QuestionTags tags={item.tags} selected={filters.tag} select={selectTag} />
                      ) : (
                        "—"
                      ),
                      <Revision item={item} />,
                      <KnowledgeActions item={item} fetching={query.isFetching || typing} />,
                    ]}
                  />
                ))}
              </ListTable>
            )}
            <ListPagination
              label="Question pages"
              page={page + 1}
              more={!!query.data?.hasMore}
              count={items.length}
              preference={preference}
              change={(next) => changePage(next - 1)}
            />
          </State>
        </section>
      </div>
      {action === "new" && <QuestionEditor tag={filters.tag} close={close} saved={created} />}
      {tagging && (
        <BulkTags
          items={tagging}
          changed={tagging.length !== selection.selected.length}
          close={(submitted) => {
            setTagging(undefined);
            if (submitted) {
              selection.clear();
              results.current?.focus();
            }
          }}
        />
      )}
    </ListLayout>
  );
}
