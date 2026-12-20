import { useState } from "react";
import { Plus, X } from "lucide-react";
import { FieldLabel } from "../../shared/ui/form-fields";
import { IconButton } from "../../shared/ui/controls";
import { parseTags, pendingTags } from "./filters";
import { TagLookup } from "./tag-lookup";
import type { QuestionTagPage } from "../../shared/types/contracts";

export function useTagDraft(initial: string[]) {
  const [tags, setTags] = useState(initial);
  const [pending, setPending] = useState("");
  const [tagError, setTagError] = useState("");
  const { prefix, term } = pendingTags(pending);
  function addTags(input = pending) {
    const next = parseTags(tags, input);
    setTagError(next.error ?? "");
    if (next.tags) {
      setTags(next.tags);
      setPending("");
    }
    return next.tags;
  }

  return { tags, setTags, pending, setPending, tagError, setTagError, addTags, prefix, term };
}

export function TagInput({
  draft,
  selectionTags,
}: {
  draft: ReturnType<typeof useTagDraft>;
  selectionTags?: Pick<QuestionTagPage["items"][number], "tag" | "count">[];
}) {
  const { tags, setTags, pending, setPending, tagError, setTagError, addTags, prefix, term } =
    draft;
  return (
    <div>
      <FieldLabel
        htmlFor="new-tag"
        label="Tags"
        description={
          selectionTags
            ? "Choose tags to remove from the selected questions."
            : "Group related questions with a shared name. Select an existing tag or type a new one."
        }
      />
      <div className="actions tag-input">
        <TagLookup
          mode="editor"
          label="Tags"
          value={pending}
          term={term}
          exclude={parseTags(tags, prefix).tags ?? tags}
          selectionTags={selectionTags}
          error={tagError}
          placeholder={selectionTags ? "Find a tag to remove" : "Find or create a tag"}
          onChange={(value) => {
            setPending(value);
            setTagError("");
          }}
          select={(tag) => addTags(prefix + tag)}
          add={() => addTags()}
        />
        <IconButton label="Add tag" onClick={() => addTags()} disabled={!pending.trim()}>
          <Plus />
        </IconButton>
      </div>
      <small id="tag-hint">Use Enter or a comma to choose up to 12 tags.</small>
      {tagError && (
        <p className="question-error" role="alert" id="tag-error">
          {tagError}
        </p>
      )}
      <div className="question-tags">
        {tags.map((tag) => (
          <button
            type="button"
            key={tag}
            aria-label={"Remove tag " + tag}
            onClick={() => {
              setTags(tags.filter((t) => t !== tag));
              setTagError("");
            }}
          >
            <span>
              {tag}
              <X aria-hidden />
            </span>
          </button>
        ))}
      </div>
    </div>
  );
}
