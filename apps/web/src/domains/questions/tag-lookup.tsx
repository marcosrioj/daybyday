import { useEffect, useId, useState, type KeyboardEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { Check, Hash, Search } from "lucide-react";
import { useSession } from "../../providers/session";
import type { QuestionTagPage } from "../../shared/types/contracts";
import { ListPagination, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { tagName, useSearchTerm } from "./filters";

type TagLookupProps = {
  mode: "directory" | "editor" | "search" | "workspace";
  label: string;
  placeholder: string;
  value: string;
  term?: string;
  onChange: (value: string) => void;
  select: (tag: string) => void;
  selected?: string;
  exclude?: string[];
  selectionTags?: Pick<QuestionTagPage["items"][number], "tag" | "count">[];
  error?: string;
  add?: () => void;
};

const suggestionCount = 6;

function emptyMessage(
  mode: TagLookupProps["mode"],
  input: string,
  exclude: string[],
  page: number,
) {
  if (mode === "editor" && exclude.includes(input)) return "This tag is already on the question.";
  if (mode === "editor" && input) return "No other matching tags. Press Enter to add your own.";
  if (mode === "directory" && !input && !page)
    return "Tags appear here when you add them to a question.";
  return "No tags found.";
}

function useMatchingTags(
  input: string,
  directory: boolean,
  page: number,
  pageSize: number,
  exclude: string[],
  enabled: boolean,
  selectionTags: TagLookupProps["selectionTags"],
) {
  const { api } = useSession();
  const search = useSearchTerm(input);
  const filters = {
    search,
    limit: directory ? pageSize : suggestionCount + Math.min(exclude.length, 12),
    offset: page * pageSize,
  };
  const query = useQuery({
    queryKey: ["question-tags", filters],
    queryFn: ({ signal }) => api.questionTags(filters, signal),
    enabled: enabled && !selectionTags && search === input,
    gcTime: 0,
    refetchInterval: directory ? 15_000 : false,
  });
  const loading = !selectionTags && (search !== input || query.isPending);
  const items =
    !enabled || loading
      ? []
      : (selectionTags?.filter((row) => row.tag.includes(input)) ?? query.data?.items ?? []);
  const options = directory
    ? items
    : items.filter(({ tag }) => !exclude.includes(tag)).slice(0, suggestionCount);
  return { query, loading, options };
}

export function TagLookup({
  mode,
  label,
  placeholder,
  value,
  term,
  onChange,
  select,
  selected,
  exclude = [],
  selectionTags,
  error,
  add,
}: TagLookupProps) {
  const listId = useId();
  const directory = mode === "directory";
  const editor = mode === "editor";
  const workspace = mode === "workspace";
  const explicitTag = (mode === "search" || workspace) && term !== undefined;
  const [page, setPage] = useState(0);
  const preference = usePageSize("tags");
  const results = usePageTarget<HTMLInputElement>((next) => setPage(next - 1));
  const [open, setOpen] = useState(false);
  const [highlight, setHighlight] = useState("");
  const input = tagName(term ?? value);
  const lookup = directory || (open && !error && (editor || !!value.trim()) && input.length <= 48);
  const { query, loading, options } = useMatchingTags(
    input,
    directory,
    page,
    preference.size,
    exclude,
    lookup,
    selectionTags,
  );
  if (page && query.isSuccess && !loading && !options.length) setPage(0);
  const expanded = lookup && (directory || editor || !!options.length || explicitTag);
  const active = options.findIndex(({ tag }) => tag === highlight);
  const activeId = active < 0 ? undefined : listId + "-" + active;

  useEffect(() => {
    if (activeId) document.getElementById(activeId)?.scrollIntoView({ block: "nearest" });
  }, [activeId]);

  function close() {
    setOpen(false);
    setHighlight("");
  }
  function choose(tag: string) {
    close();
    select(tag);
  }
  function change(text: string) {
    setPage(0);
    setHighlight("");
    setOpen(true);
    onChange(text);
  }
  function navigate(event: KeyboardEvent<HTMLInputElement>) {
    if (event.nativeEvent.isComposing) return;
    const { key } = event;
    if (key === "Escape" && (directory ? value || highlight : expanded)) {
      event.preventDefault();
      if (directory) change("");
      close();
    } else if (key === "ArrowDown" || key === "ArrowUp") {
      event.preventDefault();
      setOpen(true);
      if (!options.length) return;
      const step = key === "ArrowDown" ? 1 : -1;
      const next =
        active === -1 && step < 0
          ? options.length - 1
          : (active + step + options.length) % options.length;
      setHighlight(options[next].tag);
    } else if (key === "Enter" && options.length && (active >= 0 || directory || explicitTag)) {
      event.preventDefault();
      choose(options[Math.max(active, 0)].tag);
    } else if (add && (key === "Enter" || key === ",")) {
      event.preventDefault();
      close();
      add();
    }
  }

  const inputField = (
    <input
      ref={results.target}
      role="combobox"
      data-focus={workspace || undefined}
      id={editor ? "new-tag" : undefined}
      aria-label={label}
      aria-autocomplete="list"
      aria-expanded={expanded}
      aria-activedescendant={activeId}
      aria-controls={expanded ? listId : undefined}
      aria-describedby={editor ? (error ? "tag-hint tag-error" : "tag-hint") : undefined}
      aria-invalid={!!error}
      autoComplete="off"
      value={value}
      placeholder={placeholder}
      onChange={(event) => change(event.target.value)}
      onKeyDown={navigate}
      onFocus={() => setOpen(true)}
      onClick={() => setOpen(true)}
      onBlur={close}
    />
  );
  return (
    <div className={"tag-lookup tag-lookup-" + mode}>
      {editor ? (
        inputField
      ) : (
        <div className="search-box">
          <Search aria-hidden />
          {inputField}
        </div>
      )}
      {expanded && (
        <div className={directory || workspace ? "tag-results" : "tag-popup"}>
          {!directory && !!options.length && (
            <small>
              {selectionTags
                ? "Tags on selected questions"
                : editor
                  ? "Existing tags"
                  : workspace
                    ? "Question tags"
                    : "Filter by tag"}
            </small>
          )}
          <div
            id={listId}
            role="listbox"
            aria-label="Matching tags"
            className="tag-options"
            aria-busy={loading}
          >
            {options.map(({ tag, count }, index) => (
              <button
                type="button"
                role="option"
                key={tag}
                id={listId + "-" + index}
                tabIndex={-1}
                aria-selected={tag === selected}
                className={index === active ? "highlighted" : undefined}
                onMouseDown={(event) => event.preventDefault()}
                onClick={() => choose(tag)}
              >
                {selected === tag ? <Check aria-hidden /> : <Hash aria-hidden />}
                <span>{tag}</span>
                <span className="tag-count">{count}</span>
              </button>
            ))}
          </div>
          {loading ? (
            <p role="status">Finding tags…</p>
          ) : !selectionTags && query.isError ? (
            <p role="alert">
              Tags unavailable.{" "}
              {directory && (
                <button type="button" onClick={() => void query.refetch()}>
                  Retry
                </button>
              )}
            </p>
          ) : !options.length ? (
            <p role="status">
              {selectionTags
                ? "No matching tags on the selection."
                : emptyMessage(mode, input, exclude, page)}
            </p>
          ) : null}
          {directory && !loading && !query.isError && (
            <ListPagination
              label="Tag pages"
              page={page + 1}
              preference={preference}
              more={!!query.data?.hasMore}
              count={options.length}
              change={results.navigate}
            />
          )}
        </div>
      )}
    </div>
  );
}
