import { useState } from "react";
import type { PlanningProps } from "../domains/planning/rows";
import { PlanningSearchResults } from "../domains/planning/views";
import { questionSearch } from "../domains/questions/filters";
import { TagLookup } from "../domains/questions/tag-lookup";
import { Dialog } from "../shared/ui/controls";

type Props = {
  planning: PlanningProps;
  close: () => void;
  showQuestions: (tag: string, search: string) => void;
};

export default function WorkspaceSearch({ planning, close, showQuestions }: Props) {
  const [query, setQuery] = useState("");
  const completion = questionSearch(query);
  return (
    <Dialog title="Search" close={close}>
      <div className="stack">
        <TagLookup
          mode="workspace"
          label="Search tasks, calendar or question tags"
          placeholder="Search tasks, calendar or #tags"
          value={query}
          term={completion?.term}
          onChange={setQuery}
          select={(tag) => showQuestions(tag, completion?.prefix ?? "")}
        />
        {!completion && <PlanningSearchResults {...planning} query={query} />}
      </div>
    </Dialog>
  );
}
