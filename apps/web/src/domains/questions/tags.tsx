import { useState } from "react";
import { ChevronRight, Hash, Tags } from "lucide-react";
import { RouteLink } from "../../shared/ui/route-link";
import { TagLookup } from "./tag-lookup";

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

export function TagDirectory({ selected, select }: Selection) {
  const [search, setSearch] = useState("");
  const [open, setOpen] = useState(false);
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
        <div className="between">
          <h2>
            <Tags aria-hidden /> Tags
          </h2>
          <RouteLink page="tags" path={[]} className="record-link">
            Manage tags <ChevronRight aria-hidden />
          </RouteLink>
        </div>
        <TagLookup
          mode="directory"
          label="Find a tag"
          placeholder="Find a tag"
          value={search}
          onChange={(value) => setSearch(value.slice(0, value.startsWith("#") ? 49 : 48))}
          selected={selected}
          select={(tag) => {
            select(tag);
            setOpen(false);
          }}
        />
      </section>
    </div>
  );
}
