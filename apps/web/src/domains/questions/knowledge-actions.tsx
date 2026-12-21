import { useState } from "react";
import { createPortal } from "react-dom";
import { useQuery } from "@tanstack/react-query";
import { Eye, Pencil, Save, Trash2 } from "lucide-react";
import { useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { Question, QuestionTagPage, TagDetails } from "../../shared/types/contracts";
import { ActionIcon } from "../../shared/ui/action-icon";
import { Dialog } from "../../shared/ui/controls";
import { ActionBar } from "../../shared/ui/form-fields";
import { ActivityJump } from "../activity/activity";
import { useTagFilter } from "./tag-filter";
import { knowledgePath, type KnowledgeRoute } from "./knowledge-route";

type TagRow = QuestionTagPage["items"][number];
type Item = Question | TagRow | TagDetails;

export function questionCount(count: number | string) {
  return count + (Number(count) === 1 ? " question" : " questions");
}

function tagChanged(row: TagRow, current: Item, review?: TagDetails, latest?: TagDetails) {
  if (!("tag" in current) || current.tag !== row.tag || current.count !== row.count) return true;
  if (!review) return false;
  return (
    review.id !== row.id ||
    review.tag !== row.tag ||
    review.count !== row.count ||
    review.revision !== ("revision" in current ? current.revision : latest?.revision)
  );
}

function DeleteReview({
  item,
  disabled,
  close,
  deleted,
}: {
  item: Item;
  disabled: boolean;
  close: () => void;
  deleted: () => void;
}) {
  const { api, busy, write, error, errorCode } = useWrite();
  const filter = useTagFilter();
  const [original] = useState(item);
  const question = "question" in original;
  // A tag row carries a count but no revision. Read the exact membership before confirmation.
  const details = useQuery({
    queryKey: ["tag-review", original.id],
    queryFn: ({ signal }) => api.tag(original.id, signal),
    enabled: !question && !("revision" in original),
    gcTime: 0,
    retry: false,
  });
  const [snapshot, setSnapshot] = useState<TagDetails>();
  if (!snapshot && details.isSuccess && !details.isFetching) setSnapshot(details.data);
  const tag = "revision" in original ? original : snapshot;
  const changed =
    errorCode === "revision_conflict" ||
    (question
      ? !("question" in item) || original.version !== item.version
      : tagChanged(original, item, tag, details.data));
  const unavailable =
    busy || disabled || changed || (!question && (!tag || details.isFetching || details.isError));
  function cancel() {
    if (!busy) close();
  }
  function confirm() {
    if (unavailable) return;
    if (question) void write(() => api.deleteQuestion(original), deleted, false);
    else if (tag)
      void write(
        () => api.deleteTag(tag),
        () => {
          if (filter.tag === tag.tag) filter.select("");
          deleted();
        },
        false,
      );
  }
  return createPortal(
    <Dialog title={question ? "Delete question" : "Delete tag"} close={cancel}>
      <div className="stack delete-review">
        <div>
          <strong>{question ? original.question : "#" + original.tag}</strong>
        </div>
        {question ? (
          <p role="alert">
            Permanently delete this question and its answer? Other questions will stay unchanged.
          </p>
        ) : (
          <p role="alert">
            Remove this tag from {questionCount(original.count)}? All questions and answers will be
            kept.
          </p>
        )}
        {changed ? (
          <p role="alert">This item changed. Cancel and review its latest version.</p>
        ) : error ? (
          <p role="alert">{error}</p>
        ) : !question && details.isError ? (
          <p role="alert">Tag unavailable. Cancel and refresh the list.</p>
        ) : (
          !question && !tag && <p role="status">Checking linked questions…</p>
        )}
        <div className="actions">
          <button type="button" data-focus onClick={cancel} disabled={busy}>
            Cancel
          </button>
          <button type="button" className="danger" disabled={unavailable} onClick={confirm}>
            {busy ? "Deleting…" : "Confirm deletion"}
          </button>
        </div>
      </div>
    </Dialog>,
    document.body,
  );
}

export function KnowledgeActions({
  item,
  route,
  fetching,
}: {
  item: Item;
  route?: KnowledgeRoute;
  fetching: boolean;
}) {
  const { page, returnTo } = useRoute();
  const [deleting, setDeleting] = useState(false);
  const question = "question" in item;
  const title = question ? item.question : item.tag;
  const kind = question ? "question" : "tag";
  const destination = route ? page : "questions";
  const root = route?.root ?? knowledgePath(kind, item.id);
  const label = (text: string) => (route ? text : text + " · " + title);
  const edit = question && !item.answer ? "Add answer" : "Edit " + kind;
  const legacyDelete = route?.tail[0] === "delete";
  function close() {
    if (legacyDelete) returnTo(root, true);
    else setDeleting(false);
  }
  return (
    <>
      <div className="record-actions" role="group" aria-label={"Actions · " + title}>
        {!route && (
          <ActionIcon
            page={destination}
            path={root}
            label={label("View " + kind)}
            hint={"View " + kind + " details and activity"}
          >
            <Eye aria-hidden />
          </ActionIcon>
        )}
        <ActionIcon
          page={destination}
          path={[...root, "edit"]}
          label={label(edit)}
          hint={edit}
          tone={route ? "primary" : "default"}
        >
          <Pencil aria-hidden />
        </ActionIcon>
        <ActionIcon
          label={label("Delete " + kind)}
          hint={"Delete " + kind + " after confirmation"}
          tone="danger"
          disabled={fetching}
          aria-haspopup="dialog"
          onClick={() => setDeleting(true)}
        >
          <Trash2 aria-hidden />
        </ActionIcon>
        {route && <ActivityJump />}
      </div>
      {(deleting || legacyDelete) && (
        <DeleteReview item={item} disabled={fetching} deleted={close} close={close} />
      )}
    </>
  );
}

export function EditActions({
  item,
  close,
  busy,
  disabled,
  changed,
}: {
  item?: Question | TagDetails;
  close: () => void;
  busy: boolean;
  disabled: boolean;
  changed: boolean;
}) {
  const { path, navigate, returnTo } = useRoute();
  const deleting = path.at(-1) === "delete";
  return (
    <footer className="editor-actions">
      <ActionBar>
        <button className="primary" disabled={busy || disabled || changed}>
          <Save aria-hidden />
          {busy ? "Saving…" : item ? "Save changes" : "Save question"}
        </button>
        <button type="button" onClick={close} disabled={busy}>
          Cancel
        </button>
        {item && (
          <ActionIcon
            label="Delete"
            hint={
              "Delete this " + ("question" in item ? "question" : "tag") + " after confirmation"
            }
            tone="danger"
            aria-haspopup="dialog"
            disabled={busy || changed}
            onClick={() => navigate([...path, "delete"])}
          >
            <Trash2 aria-hidden />
          </ActionIcon>
        )}
      </ActionBar>
      {item && deleting && (
        <DeleteReview
          item={item}
          disabled={changed}
          close={() => returnTo(path.slice(0, -1), true)}
          deleted={close}
        />
      )}
    </footer>
  );
}
