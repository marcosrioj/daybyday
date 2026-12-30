import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { Pencil, Send, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { useSession, useWrite } from "../../providers/session";
import type { Schema } from "../../shared/types/contracts";
import { State } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { SmsMissing } from "./sms-others";
import { SmsPreviewCard } from "./sms-preview";
import { stateOf } from "../messages/message-text";

export const maxText = 480;

type Sent = Schema["MessageSendResultDto"];

// What a person hears after they approve a message. It is on its way, which is less than delivered.
export function announce({ state }: Sent, channel: string) {
  const { label, detail } = stateOf(state, channel);
  toast.success(`${label}. ${detail}`);
}

export function MessageField({
  label,
  description,
  value,
  change,
  disabled,
  required,
  focus,
}: {
  label: string;
  description: string;
  value: string;
  change: (value: string) => void;
  disabled: boolean;
  required?: boolean;
  focus?: boolean;
}) {
  return (
    <div>
      <Field label={label} description={description}>
        <textarea
          data-focus={focus || undefined}
          rows={3}
          maxLength={maxText}
          required={required}
          value={value}
          disabled={disabled}
          onChange={(event) => change(event.target.value)}
        />
      </Field>
      <small>
        {value.length} / {maxText}
      </small>
    </div>
  );
}

function DraftForm({ draft, close }: { draft: Schema["MessageDraftDto"]; close: () => void }) {
  const { api, write, busy, error } = useWrite();
  const [text, setText] = useState(draft.text);
  const [includeTitle, setIncludeTitle] = useState(draft.includeTitle);
  function save(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    void write(
      () =>
        api.updateMessageDraft(draft.id, { sms: { version: draft.version, text, includeTitle } }),
      close,
    );
  }
  return (
    <form className="stack field-form" onSubmit={save} autoComplete="off">
      <MessageField
        focus
        label="Your message"
        description="DayByDay puts your name in front, and shows you everything that goes out before you send it."
        value={text}
        change={setText}
        disabled={busy}
      />
      <label className="check">
        <input
          type="checkbox"
          checked={includeTitle}
          disabled={busy}
          onChange={(event) => setIncludeTitle(event.target.checked)}
        />
        <span>
          Show the title in the first message
          <small>The person and their carrier can read it. Later messages never repeat it.</small>
        </span>
      </label>
      {error && <p role="alert">{error}</p>}
      <div className="actions">
        <button className="primary" type="submit" disabled={busy}>
          Review message
        </button>
        <button type="button" disabled={busy} onClick={close}>
          Cancel
        </button>
      </div>
    </form>
  );
}

// A saved message that waits for its writer. It shows exactly what goes out, and the approval holds for this text, this
// person and this appointment only. When one of them changed, the server refuses and the new message is shown. What the
// message still needs from the writer is asked here.
export function SmsDraftReview({
  id,
  participantId,
  done,
}: {
  id: string;
  participantId: string | null;
  done: (result: "sent" | "kept" | "deleted") => void;
}) {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const [editing, setEditing] = useState(false);
  const query = useQuery({
    queryKey: ["messages", "draft", id],
    queryFn: ({ signal }) => api.messageDraft(id, signal),
    staleTime: 0,
    refetchOnWindowFocus: false,
  });
  const draft = query.data;
  const preview = draft?.preview.sms;
  return (
    <State pending={query.isPending} error={query.isError} retry={query.refetch} keep={!!draft}>
      {draft && editing ? (
        <DraftForm key={draft.version} draft={draft} close={() => setEditing(false)} />
      ) : (
        draft &&
        preview && (
          <div className="stack">
            <SmsPreviewCard preview={preview} />
            <SmsMissing problem={preview.problem} participantId={participantId} />
            {error && <p role="alert">{error}</p>}
            <div className="actions">
              <button
                className="primary"
                disabled={busy || query.isFetching || !!preview.problem}
                onClick={() =>
                  void write(
                    () => api.sendMessageDraft(draft.id, preview.approval),
                    (result) => {
                      announce(result, "sms");
                      done("sent");
                    },
                    false,
                  )
                }
              >
                <Send aria-hidden />
                Send now
              </button>
              <button disabled={busy} onClick={() => setEditing(true)}>
                <Pencil aria-hidden />
                Edit
              </button>
              <button data-focus disabled={busy} onClick={() => done("kept")}>
                Keep as draft
              </button>
              <button
                className="danger"
                disabled={busy}
                onClick={() =>
                  void write(
                    () => api.deleteMessageDraft(draft.id),
                    () => done("deleted"),
                  )
                }
              >
                <Trash2 aria-hidden />
                Delete draft
              </button>
            </div>
            <small>A text message cannot be taken back once it is sent.</small>
          </div>
        )
      )}
    </State>
  );
}
