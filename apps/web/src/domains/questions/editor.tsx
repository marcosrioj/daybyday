import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Pencil, Plus, Trash2, X } from "lucide-react";
import { useWrite } from "../../providers/session";
import { Dialog, IconButton, State } from "../../shared/ui/controls";
import type { Question } from "../../shared/types/contracts";
import { parseTags } from "./filters";
import { Revision } from "./revision";

function QuestionDetails({ item }: { item: Question }) {
  return (
    <div className="stack question-details">
      <h3>{item.question}</h3>
      {item.answer ? <p>{item.answer}</p> : <span className="badge amber">Unanswered</span>}
      {item.tags.length > 0 && <small>{item.tags.map((tag) => "#" + tag).join(" · ")}</small>}
      <Revision item={item} />
    </div>
  );
}

type EditorProps = {
  tag?: string;
  original?: Question;
  latest?: Question;
  close: () => void;
  saved: (tags: string[]) => void;
};

export function QuestionEditor({ tag, original, latest, close, saved }: EditorProps) {
  const { api, write, busy, error } = useWrite();
  const [question, setQuestion] = useState(original?.question ?? "");
  const [answer, setAnswer] = useState(original?.answer ?? "");
  const [tags, setTags] = useState(original?.tags ?? (tag ? [tag] : []));
  const [pending, setPending] = useState("");
  const [tagError, setTagError] = useState("");
  const [reviewed, setReviewed] = useState(original);
  const changed = latest && reviewed?.version !== latest.version;
  const needsAnswer = original && !original.answer;
  function addTags() {
    const next = parseTags(tags, pending);
    setTagError(next.error ?? "");
    if (next.tags) {
      setTags(next.tags);
      setPending("");
    }
    return next.tags;
  }
  function save() {
    const parsed = addTags();
    if (!parsed || !question.trim() || changed) return;
    const draft = { question: question.trim(), answer: answer.trim() || null, tags: parsed };
    void write(
      async () => {
        if (reviewed) await api.updateQuestion(reviewed, draft);
        else await api.createQuestion(draft);
      },
      () => saved(parsed),
    );
  }
  return (
    <Dialog title={original ? "Edit question" : "New question"} close={close}>
      <form
        className="stack"
        onSubmit={(e) => {
          e.preventDefault();
          save();
        }}
      >
        <label>
          Question
          <textarea
            data-focus={!needsAnswer || undefined}
            required
            rows={2}
            value={question}
            maxLength={500}
            placeholder="What should a client check before booking a meeting?"
            onChange={(e) => setQuestion(e.target.value)}
          />
        </label>
        <label>
          Answer (optional)
          <textarea
            data-focus={needsAnswer || undefined}
            rows={5}
            value={answer}
            maxLength={8000}
            placeholder="Leave blank to answer later"
            onChange={(e) => setAnswer(e.target.value)}
          />
        </label>
        <div>
          <label htmlFor="new-tag">Tags</label>
          <div className="actions tag-input">
            <input
              id="new-tag"
              autoComplete="off"
              aria-describedby={tagError ? "tag-hint tag-error" : "tag-hint"}
              aria-invalid={!!tagError}
              value={pending}
              placeholder="e.g. meetings, work"
              onChange={(e) => {
                setPending(e.target.value);
                setTagError("");
              }}
              onKeyDown={(e) => {
                if (!e.nativeEvent.isComposing && (e.key === "Enter" || e.key === ",")) {
                  e.preventDefault();
                  addTags();
                }
              }}
            />
            <IconButton label="Add tag" onClick={addTags} disabled={!pending.trim()}>
              <Plus />
            </IconButton>
          </div>
          <small id="tag-hint">Use Enter or a comma to add up to 12 tags.</small>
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
        <p className="hint">
          MCP clients with read access can use these answers to guide decisions. Keep secrets out.
        </p>
        {error && (
          <p className="question-error" role="alert">
            {error}
          </p>
        )}
        {changed && (
          <div className="panel">
            <p role="alert">
              Another client changed this question. Review the saved version before replacing it
              with your draft.
            </p>
            <QuestionDetails item={latest} />
            <button type="button" onClick={() => setReviewed(latest)}>
              Keep my draft for this version
            </button>
          </div>
        )}
        <div className="actions">
          <button className="primary" disabled={busy || !question.trim() || changed}>
            {original ? "Save changes" : "Save question"}
          </button>
          <button type="button" onClick={close}>
            Cancel
          </button>
        </div>
      </form>
    </Dialog>
  );
}

export function QuestionDialog({
  id,
  close,
  deleted,
}: {
  id: string;
  close: () => void;
  deleted: () => void;
}) {
  const { api, busy, error, write } = useWrite();
  const [editing, setEditing] = useState<Question>();
  const [removing, setRemoving] = useState<Question>();
  const query = useQuery({
    queryKey: ["question", id],
    queryFn: ({ signal }) => api.question(id, signal),
    gcTime: 0,
    refetchInterval: 15_000,
  });
  const item = query.data;
  if (editing)
    return <QuestionEditor original={editing} latest={item} close={close} saved={close} />;
  if (removing)
    return (
      <Dialog key="delete" title="Delete question?" close={() => setRemoving(undefined)}>
        <p>
          This permanently deletes the question and its answer. MCP clients will lose this context.
        </p>
        <h3 className="mt-4">{removing.question}</h3>
        {item?.version !== removing.version && (
          <p role="alert">This question changed. Cancel to review the new version.</p>
        )}
        {error && (
          <p className="question-error" role="alert">
            {error}
          </p>
        )}
        <div className="actions mt-5">
          <button data-focus onClick={() => setRemoving(undefined)}>
            Cancel
          </button>
          <button
            className="danger"
            disabled={busy || item?.version !== removing.version}
            onClick={() => void write(() => api.deleteQuestion(removing), deleted)}
          >
            Delete question
          </button>
        </div>
      </Dialog>
    );
  return (
    <Dialog title="Question and answer" close={close}>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        {item && (
          <>
            <QuestionDetails item={item} />
            <div className="actions mt-5">
              <button className="primary" onClick={() => setEditing(item)}>
                <Pencil aria-hidden />
                {item.answer ? "Edit question" : "Add answer"}
              </button>
              <button className="danger" onClick={() => setRemoving(item)}>
                <Trash2 aria-hidden />
                Delete
              </button>
            </div>
          </>
        )}
      </State>
    </Dialog>
  );
}
