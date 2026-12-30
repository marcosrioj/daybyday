import { useState } from "react";
import type { PlanningProps } from "../domains/planning/rows";
import { questionSearch } from "../domains/questions/filters";
import { TagLookup } from "../domains/questions/tag-lookup";
import { Dialog } from "../shared/ui/controls";
import type { Page } from "../shared/constants/app";
import { useSession } from "../providers/session";
import { messagesOn, useMessages } from "../domains/messages/use-messages";
import { screens, visiblePages } from "./navigation";
import { SearchResults } from "./search-results";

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
  // A page also answers to its address, so "questions" finds Memory.
  const messages = messagesOn(useMessages().data);
  const destinations = visiblePages(session.role === "admin", messages).filter((page) =>
    [page, screens[page].title.toLowerCase()].some((name) =>
      name.includes(query.trim().toLowerCase()),
    ),
  );
  return (
    <Dialog title="Search" close={close}>
      <div className="stack">
        <TagLookup
          mode="workspace"
          label="Search pages, tasks, events, questions or tags"
          placeholder="Pages, tasks, events, answers or #tags"
          value={query}
          term={completion?.term}
          onChange={(value) => setQuery(value.slice(0, 100))}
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
        {!completion && <SearchResults {...planning} text={query} />}
      </div>
    </Dialog>
  );
}
