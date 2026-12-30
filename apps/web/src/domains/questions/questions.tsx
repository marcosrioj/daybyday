import { ListFilters, ListFilterField } from "../../shared/ui/list-controls";
import { ListPagination, lastPage, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { CircleHelp, MessagesSquare, PencilLine, Plus, RefreshCw, Tags, X } from "lucide-react";
import { useRoute, useReviewRoute } from "../../shared/lib/route";
import { useSession } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import { shift, startOfDay } from "../../shared/lib/time";
import { ListLayout } from "../../shared/layout/page-layouts";
import { IconButton, State } from "../../shared/ui/controls";
import { SelectionBar, useRowSelection } from "../../shared/ui/selection";
import type { Question } from "../../shared/types/contracts";
import { EncryptionNote } from "../settings/encryption-notice";
import { QuestionRows } from "./question-rows";
import { TagPanel } from "./tag-panel";
import { questionSearch, useSearchTerm } from "./filters";
import { useTagFilter } from "./tag-filter";
import { TagLookup } from "./tag-lookup";
import { QuestionEditor } from "./editor";
import { BulkTags } from "./bulk-tags";

const initial = { search: "", tag: "", unanswered: false, updatedFrom: "", updatedTo: "" };
export function QuestionsPage({
  search: initialSearch = "",
  unanswered: initialUnanswered = false,
  updatedFrom: initialFrom = "",
  updatedTo: initialTo = "",
}: {
  search?: string;
  unanswered?: boolean;
  updatedFrom?: string;
  updatedTo?: string;
}) {
  const { api } = useSession();
  const { zone, date } = useLocale();
  const cache = useQueryClient();
  const { tag, select } = useTagFilter();
  const [fields, setFields] = useState({
    search: initialSearch,
    unanswered: initialUnanswered,
    updatedFrom: initialFrom,
    updatedTo: initialTo,
  });
  const filters = { ...fields, tag };
  const preference = usePageSize("questions");
  const limit = preference.size;
  const [page, setPage] = useState(0);
  const {
    path: [action],
    navigate,
  } = useRoute();
  const [tagging, setTagging] = useReviewRoute<Question[]>("tags");
  const [order, setOrder] = useState<"updated" | "name" | "unanswered">("updated");
  const { target: results, navigate: changePage } = usePageTarget<HTMLHeadingElement>(setPage);
  const completion = questionSearch(filters.search);
  const search = useSearchTerm(completion?.prefix ?? filters.search);
  // Both dates are included: the range runs from the start of the first day to the end of the last.
  const { updatedFrom, updatedTo, ...rest } = filters;
  const from = updatedFrom || updatedTo;
  const to = updatedTo || updatedFrom;
  const updated = from ? { from, to } : null;
  const params = {
    ...rest,
    search,
    updatedFrom: updated ? startOfDay(updated.from, zone) : undefined,
    updatedBefore: updated ? startOfDay(shift(updated.to, 1), zone) : undefined,
    sort: order === "updated" ? undefined : order,
    offset: limit * page,
    limit,
  };
  const query = useQuery({
    queryKey: ["questions", params],
    queryFn: ({ signal }) => api.questions(params, signal),
    gcTime: 60_000,
    staleTime: 0,
    refetchInterval: 15_000,
  });
  const items = query.data?.items ?? [];
  const total = Number(query.data?.total ?? 0);
  // Deleting or filtering rows can leave the current page past the end: go to the last page.
  if (query.isSuccess && page > lastPage(total, limit)) setPage(lastPage(total, limit));
  // The chip counts every unanswered question that matches the other filters, not only this page.
  const gaps = { ...params, unanswered: true, sort: undefined, offset: 0, limit: 1 };
  const open = useQuery({
    queryKey: ["questions", gaps],
    queryFn: ({ signal }) => api.questions(gaps, signal),
    enabled: !filters.unanswered,
    gcTime: 60_000,
    staleTime: 0,
    refetchInterval: 15_000,
  });
  const unanswered = filters.unanswered ? total : Number(open.data?.total ?? 0);
  const typing = search !== (completion?.prefix ?? filters.search).trim();
  const selection = useRowSelection(
    typing || query.isError ? [] : items,
    JSON.stringify([filters, page, limit, order]),
    (row) => row.id + ":" + row.version,
    25,
  );
  const filtered = !!(filters.search || filters.tag || filters.unanswered || updated);
  function change(update: Partial<typeof initial>) {
    const { tag, ...rest } = update;
    if (tag !== undefined) select(tag);
    const next = { ...fields, ...rest };
    // Keep the range in order: moving one end past the other drags the other with it.
    if (next.updatedFrom && next.updatedTo && next.updatedFrom > next.updatedTo) {
      if (rest.updatedFrom) next.updatedTo = next.updatedFrom;
      else next.updatedFrom = next.updatedTo;
    }
    setFields(next);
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
          count={
            [filters.tag, filters.unanswered, updated, order !== "updated"].filter(Boolean).length
          }
          clearLabel="Clear filters"
          clear={() => {
            change(initial);
            setOrder("updated");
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
          <ListFilterField label="Updated from">
            <input
              type="date"
              value={filters.updatedFrom}
              max={filters.updatedTo || undefined}
              onChange={(e) => change({ updatedFrom: e.target.value })}
            />
          </ListFilterField>
          <ListFilterField label="Updated to">
            <input
              type="date"
              value={filters.updatedTo}
              min={filters.updatedFrom || undefined}
              onChange={(e) => change({ updatedTo: e.target.value })}
            />
          </ListFilterField>
          <ListFilterField label="Sort by">
            <select
              aria-label="Sort by"
              value={order}
              onChange={(e) => {
                setOrder(e.target.value as typeof order);
                setPage(0);
              }}
            >
              <option value="updated">Recently updated</option>
              <option value="name">A–Z</option>
              <option value="unanswered">Unanswered first</option>
            </select>
          </ListFilterField>
        </ListFilters>
      }
    >
      <div className="question-browser">
        <TagPanel selected={filters.tag} select={selectTag} />
        <section className="panel question-results list-results" aria-labelledby="question-results">
          <div className="question-intro">
            <h2 id="question-results" tabIndex={-1} ref={results}>
              Questions and answers
            </h2>
            <p>
              Your memory, with one answer per question and tags that group them. Assistants read it
              before they decide.
            </p>
          </div>
          <div className="overview-bar question-overview">
            <div className="kind-filters" role="group" aria-label="Show">
              <button
                type="button"
                className="kind-chip"
                data-kind="unanswered"
                data-alert={(!filters.unanswered && unanswered > 0) || undefined}
                aria-pressed={filters.unanswered}
                title="Questions that still need an answer"
                onClick={() => change({ unanswered: !filters.unanswered })}
              >
                <CircleHelp aria-hidden />
                Unanswered
                <span>{unanswered}</span>
              </button>
              {updated && (
                <button
                  type="button"
                  className="selected-tag"
                  onClick={() => change({ updatedFrom: "", updatedTo: "" })}
                  title="Questions created or edited on these days"
                  aria-label={"Remove filter " + range(updated, date)}
                >
                  <PencilLine aria-hidden />
                  {range(updated, date)} <X aria-hidden />
                </button>
              )}
              {filters.tag && (
                <button
                  type="button"
                  className="selected-tag"
                  onClick={() => change({ tag: "" })}
                  aria-label={"Remove filter " + filters.tag}
                >
                  <Tags aria-hidden />#{filters.tag} <X aria-hidden />
                </button>
              )}
            </div>
            <small className="overview-note" role="status">
              {total} {total === 1 ? "question" : "questions"}
            </small>
            <div className="actions overview-actions">
              <EncryptionNote />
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
            </div>
          </div>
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
              <QuestionRows
                items={items}
                selection={selection}
                selected={filters.tag}
                select={selectTag}
                typing={typing}
                fetching={query.isFetching}
              />
            )}
            <ListPagination
              label="Question pages"
              page={page + 1}
              total={total}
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

// "Updated Dec 17" for one day and "Updated Dec 11 – Dec 17" for a longer range.
function range({ from, to }: { from: string; to: string }, date: (day: string) => string) {
  return "Updated " + date(from) + (to === from ? "" : " – " + date(to));
}
