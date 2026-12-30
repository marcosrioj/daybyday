import { useState, type FormEvent } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Pencil, Save, Send, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { ApiFailure } from "../../platform/api";
import { useSession, useWrite } from "../../providers/session";
import { base64Of } from "../../shared/lib/files";
import { visit } from "../../shared/lib/route";
import type {
  Message,
  MessageAccountStatus,
  MessageRecord,
  MessageStatus,
  Schema,
} from "../../shared/types/contracts";
import { Dialog, State } from "../../shared/ui/controls";
import { Field } from "../../shared/ui/form-fields";
import { can, useAccountName } from "./accounts";
import { EmailPreviewCard } from "./email-preview";
import { stateOf } from "./message-text";
import { ItemChips, type About } from "./thread-row";
import { threadPath } from "./use-messages";

type Preview = Schema["EmailPreviewDto"];
type Draft = Schema["MessageDraftDto"];
type Sent = Schema["MessageSendResultDto"];
type Props = {
  status: MessageStatus;
  // The tasks and events of the conversation. An email never names them by itself.
  links?: About[];
  close: () => void;
} & (
  | { mode: "new"; item?: MessageRecord }
  | { mode: "reply" | "forward"; parent: Message; account?: MessageAccountStatus }
  | { mode: "draft"; id: string; account?: MessageAccountStatus }
);

// What the writer approved, and the one request that sends exactly this.
type Review = { email: Preview; send: () => Promise<Sent> };

// The server answers with one of these when what was approved is not what would go out any more.
const conflicts = ["revision_conflict", "message_approval_changed", "draft_changed"];

// The files travel inside the request, and base64 makes them a third larger.
const maxUpload = 11 * 1024 * 1024;

const addresses = (value: string) =>
  value
    .split(/[,;]/)
    .map((part) => part.trim())
    .filter(Boolean);

const announce = ({ state }: Sent) => {
  const { label, detail } = stateOf(state, "email");
  toast.success(`${label}. ${detail}`);
};

function Check({
  label,
  detail,
  checked,
  disabled,
  change,
}: {
  label: string;
  detail?: string;
  checked: boolean;
  disabled: boolean;
  change: (checked: boolean) => void;
}) {
  return (
    <label className="check">
      <input
        type="checkbox"
        checked={checked}
        disabled={disabled}
        onChange={(event) => change(event.target.checked)}
      />
      <span>
        {label}
        {detail && <small>{detail}</small>}
      </span>
    </label>
  );
}

function AddressField({
  label,
  description,
  value,
  change,
  disabled,
  required,
}: {
  label: string;
  description: string;
  value: string;
  change: (value: string) => void;
  disabled: boolean;
  required?: boolean;
}) {
  return (
    <Field label={label} description={description}>
      <input
        data-focus={required || undefined}
        type="text"
        inputMode="email"
        autoCapitalize="none"
        spellCheck={false}
        required={required}
        value={value}
        disabled={disabled}
        onChange={(event) => change(event.target.value)}
      />
    </Field>
  );
}

// The final email with the one button that sends it. When nobody can say whether it went out, it is not offered again.
function Approval({
  review,
  draft,
  sends,
  edit,
  close,
}: {
  review: Review;
  draft?: Draft;
  sends: boolean;
  edit: () => void;
  close: () => void;
}) {
  const { api, write, busy, error } = useWrite();
  const [uncertain, setUncertain] = useState(false);
  const [deleting, setDeleting] = useState(false);
  // The approval that the server refused. A saved draft is read again and gets another one with its present words.
  const [refused, setRefused] = useState<string>();
  const { email } = review;
  const stale = refused === email.approval;
  const [first] = useState(email.approval);
  function send() {
    if (busy || uncertain || !email.approval || email.problem) return;
    void write(
      async () => {
        try {
          return await review.send();
        } catch (failure) {
          if (!(failure instanceof ApiFailure) || failure.status >= 500) setUncertain(true);
          else if (failure.code && conflicts.includes(failure.code)) setRefused(email.approval);
          throw failure;
        }
      },
      (result) => {
        announce(result);
        close();
      },
      false,
    );
  }
  if (deleting && draft)
    return (
      <div className="stack">
        <p>
          The draft is deleted here, and in your mailbox when it has it. Nothing is sent, and you
          cannot take this back.
        </p>
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button data-focus disabled={busy} onClick={() => setDeleting(false)}>
            Cancel
          </button>
          <button
            className="danger"
            disabled={busy}
            onClick={() => void write(() => api.deleteMessageDraft(draft.id), close)}
          >
            Delete the draft
          </button>
        </div>
      </div>
    );
  return (
    <div className="stack">
      <EmailPreviewCard email={email} />
      {error ? (
        <p role="alert">{error}</p>
      ) : (
        first !== email.approval && (
          <p role="status">This draft changed after you opened it. Read it again.</p>
        )
      )}
      {uncertain ? (
        <p role="alert">
          Nobody confirmed whether it went out. Look at this conversation and at your sent mail
          before you write again.
        </p>
      ) : (
        <div className="actions">
          {sends && (
            <button
              className="primary"
              disabled={busy || stale || !email.approval || !!email.problem}
              onClick={send}
            >
              <Send aria-hidden />
              Send now
            </button>
          )}
          <button disabled={busy} onClick={edit}>
            <Pencil aria-hidden />
            Edit
          </button>
          <button data-focus disabled={busy} onClick={close}>
            {draft ? "Keep as draft" : "Cancel"}
          </button>
          {draft && (
            <button className="danger" disabled={busy} onClick={() => setDeleting(true)}>
              <Trash2 aria-hidden />
              Delete draft
            </button>
          )}
        </div>
      )}
      <small>An email cannot be taken back once it is sent.</small>
    </div>
  );
}

function Editor({
  request,
  draft,
  stale = false,
  done,
}: {
  request: Props;
  draft?: Draft;
  // The draft changed in another place after the user began to write here.
  stale?: boolean;
  // Leads back to the saved draft, with what the server made of it when it was saved.
  done?: (saved?: Draft) => void;
}) {
  const { status, mode, close } = request;
  const { api, write, busy, error } = useWrite();
  const nameOf = useAccountName();
  const limits = status.email;
  const senders = status.accounts.filter(
    (item) => item.account.channel === "email" && (can(item, "send") || can(item, "drafts")),
  );
  // An answer goes out from the mailbox that has the conversation, and never from another one.
  const fixed = mode === "new" ? undefined : request.account;
  const original = draft?.preview.email;
  const parent = mode === "reply" || mode === "forward" ? request.parent.email : undefined;
  // Several mailboxes are a choice, and nobody makes it for the user.
  const [senderId, setSenderId] = useState(
    fixed?.account.id ?? (senders.length === 1 ? senders[0].account.id : ""),
  );
  const account = fixed ?? senders.find((item) => item.account.id === senderId);
  const [to, setTo] = useState(original?.to.join(", ") ?? "");
  const [cc, setCc] = useState(original?.cc.join(", ") ?? "");
  const [bcc, setBcc] = useState(original?.bcc.join(", ") ?? "");
  const [subject, setSubject] = useState(original?.subject ?? "");
  const [body, setBody] = useState(draft?.text ?? "");
  const [all, setAll] = useState(false);
  const [quote, setQuote] = useState(true);
  const [originalFiles, setOriginalFiles] = useState(!!parent?.files.length && !parent.missing);
  const [files, setFiles] = useState<File[]>([]);
  const [remove, setRemove] = useState(false);
  const [review, setReview] = useState<Review>();
  const item = mode === "new" ? request.item : undefined;
  const link = item ? { itemKind: item.itemKind, itemId: item.itemId } : {};
  const sends = can(account, mode === "reply" || mode === "forward" ? mode : "send");
  const saves = mode !== "forward" && can(account, "drafts");
  const answer = mode === "reply";
  const total = files.reduce((sum, file) => sum + file.size, 0);
  const tooMany =
    files.length > Number(limits.files) || total > Math.min(Number(limits.fileBytes), maxUpload);
  const recipients = [to, cc, bcc].flatMap(addresses).length;
  const crowded = recipients > Number(limits.recipients);
  const kept = original?.files.length ?? 0;
  const typed = [to, cc, bcc, subject, body];
  const saved = [
    original?.to.join(", ") ?? "",
    original?.cc.join(", ") ?? "",
    original?.bcc.join(", ") ?? "",
    original?.subject ?? "",
    draft?.text ?? "",
  ];
  const changed =
    files.length > 0 || remove || typed.some((value, index) => value !== saved[index]);

  // Files that a draft has stay with it until others take their place.
  async function content() {
    const attachments =
      draft && !files.length && !remove
        ? undefined
        : await Promise.all(
            files.map(async (file) => ({
              fileName: file.name,
              contentType: file.type || null,
              base64: await base64Of(file),
            })),
          );
    return { cc: addresses(cc), bcc: addresses(bcc), attachments };
  }

  function preview(event: FormEvent) {
    event.preventDefault();
    if (draft) return save();
    if (busy || !account || !sends || tooMany || crowded) return;
    void write(
      async () => {
        const more = await content();
        // The second request is the first one with the approval of the server, so nothing else can go out.
        const ask = (approval?: string) => {
          const options = { approval, preview: !approval };
          if (mode === "reply")
            return api.replyMessage(request.parent.id, {
              ...options,
              text: body,
              email: { ...more, replyAll: all, quote },
            });
          if (mode === "forward")
            return api.forwardEmail(request.parent.id, {
              ...options,
              ...more,
              to: addresses(to),
              body,
              includeAttachments: originalFiles,
            });
          return api.sendEmail({
            ...options,
            email: {
              ...more,
              ...link,
              to: addresses(to),
              subject,
              body,
              accountId: account.account.id,
            },
          });
        };
        const email = (await ask()).message?.email;
        if (!email) throw new ApiFailure(503);
        return { email, send: () => ask(email.approval) };
      },
      setReview,
      false,
    );
  }

  function save() {
    if (busy || stale || !account || !saves || tooMany || crowded) return;
    if (draft && !changed) return done?.();
    void write(
      async () => {
        const data = { ...(await content()), to: addresses(to), body };
        return draft
          ? api.updateMessageDraft(draft.id, {
              email: { ...data, subject, version: draft.version },
            })
          : api.createMessageDraft({
              email: answer
                ? {
                    ...data,
                    to: undefined,
                    replyToId: request.parent.id,
                    replyAll: all,
                  }
                : { ...data, ...link, subject, replyAll: false, accountId: account.account.id },
            });
      },
      ({ threadId, version, preview }) => {
        toast.success("Draft saved");
        if (draft) return done?.(preview ? { ...draft, text: body, version, preview } : undefined);
        close();
        if (mode === "new" && !item) visit("messages", threadPath(threadId), true);
      },
      false,
    );
  }

  if (!senders.length || (mode !== "new" && !account))
    return <p role="status">This mailbox is not connected, so nothing can be written from it.</p>;
  return (
    <div className="stack">
      <ItemChips items={item ? [item] : (request.links ?? [])} label="About" all />
      {review ? (
        <Approval review={review} sends={sends} edit={() => setReview(undefined)} close={close} />
      ) : (
        <form
          className="stack field-form"
          autoComplete="off"
          onSubmit={preview}
          data-unsaved={changed || undefined}
        >
          {mode === "new" && senders.length > 1 ? (
            <Field label="From" description="The mailbox that sends it.">
              <select
                required
                value={senderId}
                disabled={busy}
                onChange={(event) => setSenderId(event.target.value)}
              >
                <option value="">Choose a mailbox</option>
                {senders.map((choice) => (
                  <option key={choice.account.id} value={choice.account.id}>
                    {nameOf(choice.account)}
                  </option>
                ))}
              </select>
            </Field>
          ) : (
            account && <small>From {nameOf(account.account)}</small>
          )}
          {parent && (
            <p>
              {answer ? "Answer to" : "Forward"} “{parent.subject || "No subject"}” of{" "}
              {parent.from || "an unknown sender"}
            </p>
          )}
          {answer ? (
            <>
              {parent && parent.to.length + parent.cc.length > 1 && (
                <Check
                  label="Reply to everybody"
                  detail="Without this, only the writer gets it."
                  checked={all}
                  disabled={busy}
                  change={setAll}
                />
              )}
              <Check
                label="Add the original message below"
                detail="A draft holds only your own words."
                checked={quote}
                disabled={busy}
                change={setQuote}
              />
            </>
          ) : (
            <AddressField
              label="To"
              description="Separate addresses with commas."
              value={to}
              change={setTo}
              disabled={busy}
              required={!draft}
            />
          )}
          <div className="grid">
            <AddressField
              label="Cc (optional)"
              description="They get a copy, and everybody sees them."
              value={cc}
              change={setCc}
              disabled={busy}
            />
            <AddressField
              label="Bcc (optional)"
              description="They get a copy, and nobody else sees them."
              value={bcc}
              change={setBcc}
              disabled={busy}
            />
          </div>
          {crowded && <p role="alert">Use {limits.recipients} recipients or fewer.</p>}
          {!parent && (
            <Field label="Subject" description={`Up to ${limits.subjectCharacters} characters.`}>
              <input
                required
                maxLength={Number(limits.subjectCharacters)}
                value={subject}
                disabled={busy}
                onChange={(event) => setSubject(event.target.value)}
              />
            </Field>
          )}
          <Field
            label="Your message"
            description={`Plain text of up to ${limits.bodyCharacters} characters.`}
          >
            <textarea
              data-focus={answer || undefined}
              rows={8}
              required={mode !== "forward"}
              maxLength={Number(limits.bodyCharacters)}
              value={body}
              disabled={busy}
              onChange={(event) => setBody(event.target.value)}
            />
          </Field>
          {mode === "forward" && !!parent?.files.length && (
            <Check
              label="Send the original files with it"
              detail={parent.files.map(({ fileName }) => fileName).join(", ")}
              checked={originalFiles}
              disabled={busy || parent.missing}
              change={setOriginalFiles}
            />
          )}
          {kept > 0 && (
            <Check
              label="Remove the files of this draft"
              detail={original?.files.map(({ fileName }) => fileName).join(", ")}
              checked={remove || files.length > 0}
              disabled={busy || files.length > 0}
              change={setRemove}
            />
          )}
          <Field
            label={kept ? "Attach other files instead" : "Attach files (optional)"}
            description={`Up to ${limits.files} files and ${Math.floor(Math.min(Number(limits.fileBytes), maxUpload) / 1048576)} MB together.`}
          >
            <input
              type="file"
              multiple
              disabled={busy}
              onChange={(event) => setFiles(Array.from(event.target.files ?? []))}
            />
          </Field>
          {tooMany && <p role="alert">Choose fewer or smaller files.</p>}
          {error && <p role="alert">{error}</p>}
          {stale && (
            <p role="alert">
              This draft changed in another place. What you wrote is still here, so copy what you
              need. Then cancel and read the latest version.
            </p>
          )}
          <div className="actions">
            {draft ? (
              <button
                className="primary"
                type="submit"
                disabled={busy || stale || tooMany || crowded}
              >
                <Save aria-hidden />
                Save and review
              </button>
            ) : (
              <>
                {(sends || !account) && (
                  <button className="primary" type="submit" disabled={busy || tooMany || crowded}>
                    Review email
                  </button>
                )}
                {saves && (
                  <button
                    type="button"
                    disabled={busy || tooMany || crowded || !changed}
                    onClick={save}
                  >
                    <Save aria-hidden />
                    Save draft
                  </button>
                )}
              </>
            )}
            <button type="button" disabled={busy} onClick={() => (done ?? close)()}>
              Cancel
            </button>
          </div>
        </form>
      )}
    </div>
  );
}

// A draft as the server has it now, with the approval that belongs to exactly these words. When it changes in another
// place, its present words are shown, and the earlier approval sends nothing.
function SavedDraft({ request, id }: { request: Props & { mode: "draft" }; id: string }) {
  const { api } = useSession();
  const client = useQueryClient();
  const queryKey = ["messages", "draft", id];
  const query = useQuery({
    queryKey,
    queryFn: ({ signal }) => api.messageDraft(id, signal),
    staleTime: 0,
    refetchOnWindowFocus: false,
  });
  // The version that the user writes on. A newer one never takes the place of their words.
  const [editing, setEditing] = useState<Draft>();
  const latest = query.data;
  const email = latest?.preview.email;
  function done(saved?: Draft) {
    if (saved) client.setQueryData(queryKey, saved);
    setEditing(undefined);
  }
  return (
    <State pending={query.isPending} error={query.isError} retry={query.refetch} keep={!!latest}>
      {editing ? (
        <Editor
          request={request}
          draft={editing}
          stale={latest?.version !== editing.version}
          done={done}
        />
      ) : (
        latest &&
        email && (
          <div className="stack">
            <ItemChips items={request.links ?? []} label="About" all />
            <Approval
              review={{ email, send: () => api.sendMessageDraft(id, email.approval) }}
              draft={latest}
              sends={can(request.account, "send")}
              edit={() => setEditing(latest)}
              close={request.close}
            />
          </div>
        )
      )}
    </State>
  );
}

const titles = {
  new: "Write an email",
  reply: "Reply by email",
  forward: "Forward an email",
  draft: "Email draft",
};

// Writes an email in steps: the form, then the final email with everything that others will see, and only then a button
// that sends it.
export function EmailComposer(props: Props) {
  return (
    <Dialog title={titles[props.mode]} close={props.close}>
      {props.mode === "draft" ? (
        <SavedDraft request={props} id={props.id} />
      ) : (
        <Editor request={props} />
      )}
    </Dialog>
  );
}
