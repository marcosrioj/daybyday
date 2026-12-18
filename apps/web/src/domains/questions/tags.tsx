import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Check, ChevronLeft, ChevronRight, Hash, Tags } from "lucide-react";
import { useSession } from "../../providers/session";
import { SearchField, State, IconButton } from "../../shared/ui/controls";
import { useSearchTerm } from "./filters";

type Selection = { selected: string; select: (tag: string) => void };

export function QuestionTags({ tags, selected, select }: Selection & { tags: string[] }) {
  if (!tags.length) return null;
  return (
    <div className="question-tags">
      {tags.map((tag) => (
        <button
          key={tag}
          type="button"
          onClick={() => select(tag)}
          aria-label={"Filter by " + tag}
          aria-pressed={tag === selected}
        >
          <span>
            <Hash aria-hidden />
            {tag}
          </span>
        </button>
      ))}
    </div>
  );
}

const limit = 10;
export function TagDirectory({ selected, select }: Selection) {
  const { api } = useSession();
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(0);
  const [open, setOpen] = useState(false);
  const filters = { search: useSearchTerm(search), limit, offset: page * limit };
  const tags = useQuery({
    queryKey: ["question-tags", filters],
    queryFn: ({ signal }) => api.questionTags(filters, signal),
    gcTime: 0,
    refetchInterval: 15_000,
  });
  const more = tags.data?.hasMore;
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
      </button>
      <section className="panel tag-directory" aria-label="Browse by tag" id="question-tags">
        <h2>
          <Tags aria-hidden />
          Tags
        </h2>
        <SearchField
          label="Find a tag"
          placeholder="Find a tag"
          value={search}
          onChange={(value) => {
            setPage(0);
            setSearch(value.slice(0, 48));
          }}
        />
        <State pending={tags.isPending} error={tags.isError} retry={tags.refetch}>
          <div className="tag-options">
            {tags.data?.items.map(({ tag, count }) => (
              <button
                key={tag}
                aria-pressed={selected === tag}
                onClick={() => {
                  select(tag);
                  setOpen(false);
                }}
              >
                {selected === tag ? <Check aria-hidden /> : <Hash aria-hidden />}
                <span>{tag}</span>
                <span className="tag-count">{count}</span>
              </button>
            ))}
            {!tags.data?.items.length && (
              <p role="status">
                {search || page
                  ? "No tags found."
                  : "Tags appear here when you add them to a question."}
              </p>
            )}
          </div>
          {(page > 0 || more) && (
            <nav className="between" aria-label="Tag pages">
              <IconButton label="Previous tags" onClick={() => setPage(page - 1)} disabled={!page}>
                <ChevronLeft />
              </IconButton>
              <small role="status">Page {page + 1}</small>
              <IconButton label="Next tags" onClick={() => setPage(page + 1)} disabled={!more}>
                <ChevronRight />
              </IconButton>
            </nav>
          )}
        </State>
      </section>
    </div>
  );
}
