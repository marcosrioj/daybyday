import { useState } from "react";
import {
  Archive,
  Download,
  Inbox,
  Mail,
  MailOpen,
  ShieldAlert,
  ShieldCheck,
  Star,
  Trash2,
} from "lucide-react";
import { message as failureText } from "../../platform/api";
import { useSession, useWrite } from "../../providers/session";
import { download, fileSize } from "../../shared/lib/files";
import type { Message, MessageAccountStatus, Schema } from "../../shared/types/contracts";
import { IconButton } from "../../shared/ui/controls";
import { LinkedText } from "../../shared/ui/linked-text";
import { ProviderLink } from "../planning/editor-controls";
import { can } from "./accounts";
import { natureText } from "./message-text";

type Email = Schema["MessageEmailDto"];

// Everybody who wrote or got an email, one line for each header that has somebody.
export function EmailHeaders({
  headers,
}: {
  headers: { [name: string]: string | string[] | undefined };
}) {
  return (
    <dl className="message-headers">
      {Object.entries(headers).map(([name, value]) => {
        const text = Array.isArray(value) ? value.join(", ") : value;
        return (
          text && (
            <div key={name}>
              <dt>{name}</dt>
              <dd>{text}</dd>
            </div>
          )
        );
      })}
    </dl>
  );
}

function Files({ message, email }: { message: Message; email: Email }) {
  const { api } = useSession();
  const [problem, setProblem] = useState("");
  const [busy, setBusy] = useState("");
  if (!email.files.length) return null;
  async function open(file: Schema["MessageFileDto"]) {
    setProblem("");
    setBusy(file.id);
    try {
      const { base64 } = await api.messageFile(message.id, file.id);
      download(file.fileName, file.contentType, base64 ?? "");
    } catch (failure) {
      setProblem(failureText(failure));
    } finally {
      setBusy("");
    }
  }
  return (
    <>
      <ul className="message-files" aria-label="Files">
        {email.files.map((file) => (
          <li key={file.id}>
            <span>
              {file.fileName} <small>{fileSize(Number(file.size))}</small>
            </span>
            <IconButton
              label={"Download " + file.fileName}
              disabled={!!busy}
              onClick={() => void open(file)}
            >
              <Download />
            </IconButton>
          </li>
        ))}
      </ul>
      {problem && <p role="alert">{problem}</p>}
    </>
  );
}

// What is worth knowing before somebody trusts or answers an email.
function notes({ direction, leg }: Message, email: Email) {
  const arrived = direction === "in" && leg !== "owner";
  return [
    arrived && !email.verified && "Your mail service could not confirm who sent this.",
    !email.kept &&
      "You did not choose to save new email, so only its place is saved here. Read it in your mailbox.",
    email.kept && email.missing && "It is no longer in your mailbox. This is the copy saved here.",
    email.kept && email.shortened && "Only a part is shown here. Your mailbox has all of it.",
  ].filter((note) => note !== false);
}

// The text of an email as its writer wrote it. What they quoted stays folded, because the conversation shows it already.
export function EmailText({ message, email }: { message: Message; email: Email }) {
  const nature = natureText(email.nature);
  return (
    <>
      <details className="message-details">
        <summary>
          {email.from || "No sender"}
          {email.to.length > 0 && ` to ${email.to[0]}`}
          {email.to.length + email.cc.length > 1 &&
            ` and ${email.to.length + email.cc.length - 1} more`}
        </summary>
        <EmailHeaders
          headers={{
            Subject: email.subject,
            From: email.from,
            "Reply to": email.replyTo,
            To: email.to,
            Cc: email.cc,
            Bcc: email.bcc,
          }}
        />
      </details>
      {(nature || email.spam || email.trashed) && (
        <div className="actions">
          {nature && <span className="badge">{nature}</span>}
          {email.spam && <span className="badge amber">In spam</span>}
          {email.trashed && <span className="badge amber">In Trash</span>}
        </div>
      )}
      {message.text ? (
        <p className="message-text">
          <LinkedText text={message.text} />
        </p>
      ) : (
        email.kept && <p>{email.quoted ? "No words of their own." : "No text."}</p>
      )}
      {email.quoted && (
        <details className="message-quoted">
          <summary>Quoted text</summary>
          <p className="message-text">{email.quoted}</p>
        </details>
      )}
      <Files message={message} email={email} />
      {notes(message, email).map((note) => (
        <p key={note} className="message-reason">
          {note}
        </p>
      ))}
    </>
  );
}

// Changes the mail where it lives. What is read or done in DayByDay is something else and changes nothing there.
export function MailboxActions({
  message,
  email,
  account,
}: {
  message: Message;
  email: Email;
  account: MessageAccountStatus;
}) {
  const { api, write, busy, error } = useWrite();
  const organize = can(account, "organize");
  const trash = can(account, "trash");
  if ((!organize && !trash) || email.missing || !email.remoteId || message.state === "draft")
    return null;
  const change = (next: Schema["MailboxChangeRequestDto"]) => () =>
    void write(() => api.changeMailboxMessage(message.id, next));
  return (
    <details className="message-mailbox">
      <summary>Change it in the mailbox</summary>
      <div className="actions">
        {organize && !email.trashed && (
          <>
            <button disabled={busy} onClick={change({ read: !email.seen })}>
              {email.seen ? <Mail aria-hidden /> : <MailOpen aria-hidden />}
              {email.seen ? "Mark unread there" : "Mark read there"}
            </button>
            <button disabled={busy} onClick={change({ starred: !email.starred })}>
              <Star aria-hidden />
              {email.starred ? "Remove star" : "Add star"}
            </button>
            {!email.spam && (
              <button disabled={busy} onClick={change({ archived: email.inbox })}>
                {email.inbox ? <Archive aria-hidden /> : <Inbox aria-hidden />}
                {email.inbox ? "Archive" : "Move to inbox"}
              </button>
            )}
            <button disabled={busy} onClick={change({ spam: !email.spam })}>
              {email.spam ? <ShieldCheck aria-hidden /> : <ShieldAlert aria-hidden />}
              {email.spam ? "Not spam" : "Move to spam"}
            </button>
          </>
        )}
        {trash && (
          <button disabled={busy} onClick={change({ trashed: !email.trashed })}>
            {email.trashed ? <Inbox aria-hidden /> : <Trash2 aria-hidden />}
            {email.trashed ? "Take out of Trash" : "Move to Trash"}
          </button>
        )}
        <ProviderLink href={email.link} />
      </div>
      {error && <p role="alert">{error}</p>}
      <small>These change the email at your mail service. The copy here stays.</small>
    </details>
  );
}
