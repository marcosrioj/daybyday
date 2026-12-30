import { useState, type FormEvent } from "react";
import { Send } from "lucide-react";
import { useWrite } from "../../providers/session";
import type { SmsPreview } from "../../shared/types/contracts";
import { announce, MessageField } from "./sms-draft";
import { SmsPreviewCard } from "./sms-preview";

// Writes in a conversation that the other person already knows. The final text is shown before anything goes out.
export function SmsReply({ threadId, person }: { threadId: string; person: string }) {
  const { api, write, busy, error } = useWrite();
  const [text, setText] = useState("");
  const [preview, setPreview] = useState<SmsPreview>();
  function review(event: FormEvent) {
    event.preventDefault();
    if (busy || !text.trim()) return;
    void write(() => api.previewSms({ threadId, text, includeTitle: false }), setPreview, false);
  }
  function send(approved: SmsPreview) {
    if (busy) return;
    void write(
      async () => {
        try {
          return await api.replyMessageThread(threadId, text, approved.approval);
        } catch (failure) {
          // Something changed meanwhile, so what was approved is not what would go out.
          setPreview(undefined);
          throw failure;
        }
      },
      (result) => {
        setText("");
        setPreview(undefined);
        announce(result, "sms");
      },
      false,
    );
  }
  return (
    <section className="panel stack" aria-label="Write a message">
      <h2>Write to {person}</h2>
      {preview ? (
        <>
          <SmsPreviewCard preview={preview} />
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button
              className="primary"
              disabled={busy || !!preview.problem}
              onClick={() => send(preview)}
            >
              <Send aria-hidden />
              Send now
            </button>
            <button disabled={busy} onClick={() => setPreview(undefined)}>
              Edit
            </button>
          </div>
          <small>A text message cannot be taken back once it is sent.</small>
        </>
      ) : (
        <form
          className="stack field-form"
          onSubmit={review}
          autoComplete="off"
          data-unsaved={text ? true : undefined}
        >
          <MessageField
            label="Your message"
            description="Your first and last name are put in front. A message never changes a task or an event."
            value={text}
            change={setText}
            disabled={busy}
          />
          {error && <p role="alert">{error}</p>}
          <div className="actions">
            <button className="primary" type="submit" disabled={busy || !text.trim()}>
              Review message
            </button>
          </div>
        </form>
      )}
    </section>
  );
}
