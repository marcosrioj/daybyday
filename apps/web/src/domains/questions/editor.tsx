import { useState } from "react";
import { MessagesSquare, Tags } from "lucide-react";
import { useWrite } from "../../providers/session";
import { EditPage } from "../../shared/layout/edit-page";
import { Dialog } from "../../shared/ui/controls";
import { Field, FormSection } from "../../shared/ui/form-fields";
import { EditActions, questionCount } from "./knowledge-actions";
import { parseTags, tagName } from "./filters";
import { FormattedText } from "../../shared/ui/formatted-text";
import type { Question, TagDetails } from "../../shared/types/contracts";
import { useEncryption } from "../settings/use-encryption";
import { useTagFilter } from "./tag-filter";
import { TagInput, useTagDraft } from "./tag-input";
import { Revision } from "./revision";

function QuestionDetails({ item }: { item: Question }) {
  return (
    <div className="stack question-details">
      <h3>{item.question}</h3>
      {item.answer ? (
        <FormattedText text={item.answer} />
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
  unavailable?: boolean;
  latest?: Question;
  close: () => void;
  saved: (tags: string[]) => void;
};

export function QuestionEditor({ tag, latest, unavailable, close, saved }: EditorProps) {
  const [original] = useState(latest);
  const { api, write, busy, error } = useWrite();
  const encryption = useEncryption().data;
  const [question, setQuestion] = useState(original?.question ?? "");
  const [answer, setAnswer] = useState(original?.answer ?? "");
  const tagDraft = useTagDraft(original?.tags ?? (tag ? [tag] : []));
  const [reviewed, setReviewed] = useState(original);
  const changed = !!latest && reviewed?.version !== latest.version;
  const dirty =
    !!original &&
    (question !== original.question ||
      answer !== (original.answer ?? "") ||
      !!tagDraft.pending.trim() ||
      JSON.stringify(tagDraft.tags) !== JSON.stringify(original.tags));
  const needsAnswer = original && !original.answer;
  function save() {
    const parsed = tagDraft.addTags();
    if (!parsed || !question.trim() || changed || unavailable || busy) return;
    const draft = { question: question.trim(), answer: answer.trim() || null, tags: parsed };
    void write(
      async () => {
        if (reviewed) await api.updateQuestion(reviewed, draft);
        else await api.createQuestion(draft);
      },
      () => saved(parsed),
    );
  }
  const form = (
    <form
      className="stack field-form"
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
        {encryption &&
          (encryption.encrypted
            ? "Your question and answer are encrypted with your key. "
            : "Your question and answer are not encrypted yet. Create your key under Settings → Encryption. ")}
        MCP clients with read access can use these answers to guide decisions. Keep secrets out.
      </p>
      {error && (
        <p className="question-error" role="alert">
          {error}
        </p>
      )}
      {unavailable && <p role="alert">This question is unavailable. Your draft is still here.</p>}
      {changed && latest && (
        <div className="panel">
          <p role="alert">
            Another client changed this question. Review the saved version before replacing it with
            your draft.
          </p>
          <QuestionDetails item={latest} />
          <button type="button" onClick={() => setReviewed(latest)}>
            Keep my draft for this version
          </button>
        </div>
      )}
      <EditActions
        item={reviewed}
        busy={busy}
        close={close}
        disabled={!question.trim()}
        changed={changed || !!unavailable}
      />
    </form>
  );
  return original ? (
    <EditPage
      title={original.question}
      icon={MessagesSquare}
      busy={busy}
      close={close}
      dirty={dirty}
    >
      {form}
    </EditPage>
  ) : (
    <Dialog title="New question" close={close}>
      {form}
    </Dialog>
  );
}

export function TagEditor({
  latest,
  close,
  unavailable,
}: {
  latest: TagDetails;
  close: () => void;
  unavailable: boolean;
}) {
  const { api, busy, error, write } = useWrite();
  const [original] = useState(latest);
  const filter = useTagFilter();
  const [input, setInput] = useState(original.tag);
  const name = tagName(input);
  const invalid = input.includes(",") ? "Enter one tag name." : parseTags([], input).error;
  const disabled = !!invalid || !name || name === original.tag;
  const changed = original.revision !== latest.revision;
  return (
    <EditPage
      title={"#" + original.tag}
      icon={Tags}
      busy={busy}
      close={close}
      dirty={input !== original.tag}
    >
      <form
        className="stack field-form"
        onSubmit={(event) => {
          event.preventDefault();
          if (busy || disabled || changed || unavailable) return;
          void write(
            () => api.renameTag(original, name),
            () => {
              if (filter.tag === original.tag) filter.select(name);
              close();
            },
          );
        }}
      >
        <FormSection title="Rename tag">
          <Field
            label="Tag name"
            description="Use up to 48 letters, numbers, spaces, dots, underscores or hyphens. Names are saved in lower case."
          >
            <input
              required
              data-focus
              value={input}
              maxLength={48}
              autoComplete="off"
              aria-invalid={!!invalid}
              onChange={(event) => setInput(event.target.value)}
            />
          </Field>
          <p>
            Renaming this tag will update {questionCount(original.count)}. The answers and other
            tags will stay unchanged.
          </p>
        </FormSection>
        {invalid && (
          <p role="alert" className="question-error">
            {invalid}
          </p>
        )}
        {error && (
          <p role="alert" className="question-error">
            {error}
          </p>
        )}
        {unavailable ? (
          <p role="alert">This tag is unavailable. Your draft is still here.</p>
        ) : (
          changed && (
            <p role="alert">
              The tag or its linked questions changed. Cancel and review the latest version before
              renaming it.
            </p>
          )
        )}
        <EditActions
          item={original}
          close={close}
          busy={busy}
          changed={changed || unavailable}
          disabled={disabled}
        />
      </form>
    </EditPage>
  );
}
