import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Pencil, Save, Trash2 } from "lucide-react";
import { useRoute } from "../../shared/lib/route";
import { useSession, useWrite } from "../../providers/session";
import { Dialog, State } from "../../shared/ui/controls";
import { ActionBar, Field, FormSection } from "../../shared/ui/form-fields";
import { LinkedText } from "../../shared/ui/linked-text";
import type { Question } from "../../shared/types/contracts";
import { TagInput, useTagDraft } from "./tag-input";
import { Revision } from "./revision";

function QuestionDetails({ item }: { item: Question }) {
  return (
    <div className="stack question-details">
      <h3>{item.question}</h3>
      {item.answer ? (
        <p>
          <LinkedText text={item.answer} />
        </p>
      ) : (
        <span className="badge amber">Unanswered</span>
      )}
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
  const tagDraft = useTagDraft(original?.tags ?? (tag ? [tag] : []));
  const [reviewed, setReviewed] = useState(original);
  const changed = latest && reviewed?.version !== latest.version;
  const needsAnswer = original && !original.answer;
  function save() {
    const parsed = tagDraft.addTags();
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
        className="stack portal-form"
        onSubmit={(e) => {
          e.preventDefault();
          save();
        }}
      >
        <FormSection title="Decision guidance">
          <Field
            label="Question"
            description="Ask about one preference or decision you want to remember."
          >
            <textarea
              data-focus={!needsAnswer || undefined}
              required
              rows={2}
              value={question}
              maxLength={500}
              placeholder="What should a client check before booking a meeting?"
              onChange={(e) => setQuestion(e.target.value)}
            />
          </Field>
          <Field
            label="Answer (optional)"
            description="Describe your preference or leave the question open for later."
          >
            <textarea
              data-focus={needsAnswer || undefined}
              rows={5}
              value={answer}
              maxLength={8000}
              placeholder="Leave blank to answer later"
              onChange={(e) => setAnswer(e.target.value)}
            />
          </Field>
        </FormSection>
        <TagInput draft={tagDraft} />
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
        <ActionBar>
          <button className="primary" disabled={busy || !question.trim() || changed}>
            <Save aria-hidden />
            {busy ? "Saving…" : original ? "Save changes" : "Save question"}
          </button>
          <button type="button" onClick={close}>
            Cancel
          </button>
        </ActionBar>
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
  const { api } = useSession();
  const {
    path: [action],
    navigate,
  } = useRoute();
  const query = useQuery({
    queryKey: ["question", id],
    queryFn: ({ signal }) => api.question(id, signal),
    gcTime: 0,
    refetchInterval: 15_000,
  });
  const item = query.data;
  if (item && action === "edit")
    return <QuestionEditor original={item} latest={item} close={close} saved={close} />;
  if (item && action === "delete")
    return (
      <DeleteQuestion item={item} cancel={() => navigate(["view", id], true)} deleted={deleted} />
    );
  return (
    <Dialog title="Question and answer" close={close}>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        {item && (
          <>
            <QuestionDetails item={item} />
            <ActionBar>
              <button className="primary" onClick={() => navigate(["edit", id])}>
                <Pencil aria-hidden />
                {item.answer ? "Edit question" : "Add answer"}
              </button>
              <button className="danger" onClick={() => navigate(["delete", id])}>
                <Trash2 aria-hidden />
                Delete
              </button>
            </ActionBar>
          </>
        )}
      </State>
    </Dialog>
  );
}

function DeleteQuestion({
  item,
  cancel,
  deleted,
}: {
  item: Question;
  cancel: () => void;
  deleted: () => void;
}) {
  const { api, busy, error, write } = useWrite();
  const [removing] = useState(item);
  return (
    <Dialog title="Delete question?" close={cancel}>
      <p>
        This permanently deletes the question and its answer. MCP clients will lose this context.
      </p>
      <h3 className="mt-4">{removing.question}</h3>
      {item.version !== removing.version && (
        <p role="alert">This question changed. Cancel to review the new version.</p>
      )}
      {error && (
        <p className="question-error" role="alert">
          {error}
        </p>
      )}
      <ActionBar>
        <button data-focus onClick={cancel}>
          Cancel
        </button>
        <button
          className="danger"
          disabled={busy || item.version !== removing.version}
          onClick={() => void write(() => api.deleteQuestion(removing), deleted)}
        >
          Delete question
        </button>
      </ActionBar>
    </Dialog>
  );
}
