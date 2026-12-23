import { useState } from "react";
import type { Question } from "../../shared/types/contracts";
import { BatchDialog } from "../../shared/ui/batch-dialog";
import { useUndo } from "../planning/undo";
import { parseTags } from "./filters";
import { TagInput, useTagDraft } from "./tag-input";

export function tagChanges(items: Question[], tags: string[], remove: boolean) {
  return items.flatMap((item) => {
    const next = remove
      ? item.tags.filter((tag) => !tags.includes(tag))
      : [...new Set([...item.tags, ...tags])];
    return next.length === item.tags.length ? [] : [{ item, tags: next }];
  });
}

type Props = {
  items: Question[];
  changed: boolean;
  close: (submitted: boolean) => void;
};

function tagCounts(items: Question[]) {
  const counts = new Map<string, number>();
  for (const item of items) {
    for (const tag of item.tags) counts.set(tag, (counts.get(tag) ?? 0) + 1);
  }
  return [...counts]
    .map(([tag, count]) => ({ tag, count }))
    .sort((a, b) => b.count - a.count || a.tag.localeCompare(b.tag, "en-CA"));
}

export function BulkTags({ items, changed, close }: Props) {
  const draft = useTagDraft([]);
  const remember = useUndo();
  const [remove, setRemove] = useState(false);
  const parsed = parseTags(draft.tags, draft.pending);
  const changes = tagChanges(items, parsed.tags ?? [], remove);
  const overflow = changes.some((row) => row.tags.length > 12);

  return (
    <BatchDialog
      title="Edit tags"
      action={remove ? "Remove tags" : "Add tags"}
      rows={changes}
      describe={({ item }) => item.question}
      changed={changed}
      disabled={overflow}
      apply={(api, rows) => api.tagQuestions(rows)}
      done={(count) => "Tags changed on " + count + (count === 1 ? " question" : " questions")}
      saved={remember}
      close={close}
    >
      <p>
        Only tags will change on the {items.length} selected{" "}
        {items.length === 1 ? "question" : "questions"}. Questions with no changes will be skipped.
      </p>
      <div className="actions" role="group" aria-label="Tag action">
        <button aria-pressed={!remove} onClick={() => setRemove(false)}>
          Add tags
        </button>
        <button aria-pressed={remove} onClick={() => setRemove(true)}>
          Remove tags
        </button>
      </div>
      <TagInput draft={draft} selectionTags={remove ? tagCounts(items) : undefined} />
      {parsed.error && !draft.tagError && <p role="alert">{parsed.error}</p>}
      {overflow && (
        <p role="alert">
          This would exceed 12 tags on a question. Choose fewer tags or change the selection.
        </p>
      )}
      {!!parsed.tags?.length && !changes.length && <p role="status">No tags would change.</p>}
    </BatchDialog>
  );
}
