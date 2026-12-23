import { useState } from "react";
import type { PlanningProps } from "../domains/planning/rows";
import { PlanningSearchResults } from "../domains/planning/views";
import { questionSearch } from "../domains/questions/filters";
import { TagLookup } from "../domains/questions/tag-lookup";
import { Dialog } from "../shared/ui/controls";
import type { Page } from "../shared/constants/app";
import { useSession } from "../providers/session";
import { screens, visiblePages } from "./navigation";

type Props = {
  planning: PlanningProps;
  go: (page: Page) => void;
  close: () => void;
  showQuestions: (tag: string, search: string) => void;
};

export default function WorkspaceSearch({ planning, go, close, showQuestions }: Props) {
  const [query, setQuery] = useState("");
  const completion = questionSearch(query);
  const { session } = useSession();
  // A page also answers to its address, so "questions" finds Knowledge.
  const destinations = visiblePages(session.role === "admin").filter((page) =>
    [page, screens[page].title.toLowerCase()].some((name) =>
      name.includes(query.trim().toLowerCase()),
    ),
  );
  return (
    <Dialog title="Search" close={close}>
      <div className="stack">
        <TagLookup
          mode="workspace"
          label="Search pages, tasks, calendar or question tags"
          placeholder="Search pages, tasks, calendar or #tags"
          value={query}
          term={completion?.term}
          onChange={setQuery}
          select={(tag) => showQuestions(tag, completion?.prefix ?? "")}
        />
        {!completion && destinations.length > 0 && (
          <nav className="page-launcher" aria-label="Go to page">
            {destinations.map((page) => {
              const { title, icon: Icon } = screens[page];
              return (
                <button key={page} onClick={() => go(page)}>
                  <Icon aria-hidden />
                  {title}
                </button>
              );
            })}
          </nav>
        )}
        {!completion && <PlanningSearchResults {...planning} query={query} />}
      </div>
    </Dialog>
  );
}
