import { useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
  ChevronLeft,
  ChevronRight,
  ListFilter,
  MessagesSquare,
  Plus,
  RefreshCw,
  Tags,
  X,
} from "lucide-react";
import { useRoute, useReviewRoute } from "../../shared/lib/route";
import { useSession } from "../../providers/session";
import { Revision } from "./revision";
import { ListLayout } from "../../shared/layout/page-layouts";
import { IconButton, State } from "../../shared/ui/controls";
import { RowCheck, SelectionBar, useRowSelection } from "../../shared/ui/selection";
import type { Question } from "../../shared/types/contracts";
import { QuestionTags, TagDirectory } from "./tags";
import { questionSearch, useSearchTerm } from "./filters";
import { TagLookup } from "./tag-lookup";
import { QuestionDialog, QuestionEditor } from "./editor";
import { BulkTags } from "./bulk-tags";

const limit = 25;
const initial = { search: "", tag: "", unanswered: false };
export function QuestionsPage({
  tag = "",
  search: initialSearch = "",
}: {
  tag?: string;
  search?: string;
}) {
  const { api } = useSession();
  const cache = useQueryClient();
  const [filters, setFilters] = useState({ ...initial, tag, search: initialSearch });
  const [page, setPage] = useState(0);
  const {
    path: [action, id],
    navigate,
  } = useRoute();
  const [tagging, setTagging] = useReviewRoute<Question[]>("tags");
  const [order, setOrder] = useState("latest");
  const results = useRef<HTMLHeadingElement>(null);
  const completion = questionSearch(filters.search);
  const search = useSearchTerm(completion?.prefix ?? filters.search);
  const params = { ...filters, search, offset: limit * page, limit };
  const query = useQuery({
    queryKey: ["questions", params],
    queryFn: ({ signal }) => api.questions(params, signal),
    gcTime: 0,
    refetchInterval: 15_000,
  });
  const items = [...(query.data?.items ?? [])];
  if (order === "name") items.sort((a, b) => a.question.localeCompare(b.question, "en-CA"));
  if (order === "unanswered") items.sort((a, b) => Number(!!a.answer) - Number(!!b.answer));
  const typing = search !== (completion?.prefix ?? filters.search).trim();
  const selection = useRowSelection(
    typing || query.isError ? [] : items,
    JSON.stringify([filters, page]),
    (row) => row.id + ":" + row.version,
  );
  const filtered = !!(filters.search || filters.tag || filters.unanswered);
  function change(update: Partial<typeof initial>) {
    setFilters({ ...filters, ...update });
    setPage(0);
  }
  function selectTag(tag: string) {
    change({ tag: filters.tag === tag ? "" : tag });
    results.current?.focus();
  }
  function changePage(next: number) {
    setPage(next);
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
        <>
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
          <button
            aria-pressed={filters.unanswered}
            onClick={() => change({ unanswered: !filters.unanswered })}
          >
            <ListFilter aria-hidden /> Unanswered
          </button>
          <button className="primary" onClick={() => navigate(["new"])}>
            <Plus aria-hidden />
            New question
          </button>
        </>
      }
    >
      <div className="question-browser">
        <TagDirectory selected={filters.tag} select={selectTag} />
        <section className="panel question-results" aria-labelledby="question-results">
          <div className="between">
            <h2 id="question-results" tabIndex={-1} ref={results}>
              Questions and answers
            </h2>
            <div className="actions question-filters">
              {filters.tag && (
                <button
                  className="selected-tag"
                  onClick={() => change({ tag: "" })}
                  aria-label={"Remove filter " + filters.tag}
                >
                  #{filters.tag} <X aria-hidden />
                </button>
              )}
              {filtered && (
                <button className="quiet" onClick={() => change(initial)}>
                  Clear filters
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
                {!selection.selected.length && (
                  <select
                    aria-label="Sort this page"
                    value={order}
                    onChange={(e) => setOrder(e.target.value)}
                  >
                    <option value="latest">Recently updated</option>
                    <option value="name">A–Z on this page</option>
                    <option value="unanswered">Unanswered first</option>
                  </select>
                )}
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
            <ul className="question-list">
              {items.map((item) => (
                <li key={item.id} data-selected={selection.has(item) || undefined}>
                  <RowCheck
                    label={"Select " + item.question}
                    checked={selection.has(item)}
                    disabled={typing}
                    onChange={() => selection.toggle(item)}
                  />
                  <button
                    className="question-link"
                    onClick={() => navigate(["view", item.id])}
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
                    <ChevronRight aria-hidden />
                  </button>
                  <div className="question-footer">
                    <QuestionTags tags={item.tags} selected={filters.tag} select={selectTag} />
                    <Revision item={item} />
                  </div>
                </li>
              ))}
            </ul>
            {(page > 0 || query.data?.hasMore) && (
              <nav className="actions pager" aria-label="Question pages">
                <button onClick={() => changePage(page - 1)} disabled={!page}>
                  <ChevronLeft aria-hidden />
                  Previous
                </button>
                <span role="status">Page {page + 1}</span>
                <button onClick={() => changePage(page + 1)} disabled={!query.data?.hasMore}>
                  Next
                  <ChevronRight aria-hidden />
                </button>
              </nav>
            )}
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
      {["view", "edit", "delete"].includes(action) && id && /^[A-Za-z0-9_-]+$/.test(id) && (
        <QuestionDialog
          key={id}
          id={id}
          close={close}
          deleted={() => {
            close();
            if (page && items.length === 1) changePage(page - 1);
          }}
        />
      )}
    </ListLayout>
  );
}
