import { useState, type FormEvent } from "react";
import { Trash2 } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { Dialog } from "../../shared/ui/controls";

// Plain-language description of what this installation keeps. It does not need a session, so it also opens at
// /privacy for anyone.
export function PrivacyStatement() {
  return (
    <article className="panel stack" aria-labelledby="privacy-title">
      <div>
        <h2 id="privacy-title">Privacy statement</h2>
        <p>
          Last updated December 21, 2026. This describes what this DayByDay installation does with
          your information. It is a plain description, not a legal agreement.
        </p>
      </div>
      <h3>Who runs it</h3>
      <p>
        Whoever installed DayByDay runs its computer and its database. Admins manage accounts and
        settings of the installation. There is no advertising, no analytics and no tracking cookie.
        For any question about your information, ask the person who gave you this address.
      </p>
      <h3>What it keeps about you</h3>
      <ul>
        <li>
          Your account email, the ID that your sign-in provider gives you, when you joined and when
          you last signed in.
        </li>
        <li>
          Your questions, answers and tags with their history, and your tasks, events, lists,
          checklists and attachments with their history.
        </li>
        <li>
          Your activity log, and the assistant (MCP) connections you approve with the permissions
          you gave them.
        </li>
        <li>
          If you connect an account under Integrations: an access token for it, kept encrypted. If
          you allow mail: your sorting settings, recent message IDs and notifications.
        </li>
        <li>Backups you create.</li>
      </ul>
      <h3>What leaves this installation</h3>
      <ul>
        <li>
          Your provider, such as Google, receives your sign-in and, when you connect it, your task,
          calendar and mail requests, under permissions you approve.
        </li>
        <li>
          If you turn on email sorting, DayByDay reads each new inbox message and sends its sender,
          recipients, subject and up to 12,000 characters of text to OpenAI, using the one OpenAI
          key of this installation, to decide whether it becomes a task or an event. It does not
          keep the message. The activity log can keep message IDs, subjects and the text of mail you
          send or change through an assistant.
        </li>
        <li>
          An assistant that you connect receives what it reads through the permissions you gave it.
        </li>
        <li>
          Your browser reaches this installation through the network connection its host uses, for
          example a Cloudflare tunnel. That provider can see that traffic exists.
        </li>
      </ul>
      <h3>What others can see</h3>
      <p>
        The People page shows admins your email, your role, when you joined and when you last signed
        in. The application never shows your questions, tasks, mail or activity to anyone else,
        admins included. Whoever runs the computer and the database can read the files and backups
        on it. Your access tokens are encrypted in the database with a key that the host keeps in
        its environment, which protects a copied database but not against an administrator of that
        computer. Only share what you are comfortable with that person being able to reach.
      </p>
      <h3>Keeping, copying and deleting</h3>
      <ul>
        <li>
          Your information stays until you or an admin remove your account. The history of your
          changes, which keeps the text you overwrote so that you can undo, is deleted after 180
          days. Your questions, tasks and events stay.
        </li>
        <li>
          <strong>Remove my account</strong> in this section deletes your questions, planning data,
          activity, assistant connections, access tokens, mail settings and backups. An admin can
          also remove you from People.
        </li>
        <li>
          Copies of the whole database that the host keeps, or that you downloaded, stay until they
          are deleted. Removing your account does not revoke access at your provider. Remove
          DayByDay there too if you want that.
        </li>
        <li>
          To keep a copy of your own data, choose <strong>Create backup</strong> in Backups and
          download it.
        </li>
      </ul>
      <h3>Cookies and your browser</h3>
      <p>
        DayByDay sets one sign-in cookie and one anti-forgery cookie, both needed to keep you signed
        in safely. Your theme and page-size choices stay in your browser.
      </p>
      <h3>Limits</h3>
      <p>
        Admins can close sign-up or limit how many people join and how much each person keeps. This
        installation has not had an outside security review, and whoever runs it may stop it at any
        time.
      </p>
    </article>
  );
}

// Everyone can remove their own account and everything it holds. The server keeps the last admin.
function RemoveAccount() {
  const { api, session, signOut } = useSession();
  const { write, busy, error } = useWrite();
  const [open, setOpen] = useState(false);
  const [typed, setTyped] = useState("");
  const email = session.email ?? "";
  const ready = email !== "" && typed.trim().toLowerCase() === email.toLowerCase();
  function remove(event: FormEvent) {
    event.preventDefault();
    if (!ready || busy || import.meta.env.DEV) return;
    void write(
      () => api.removeAccount(typed.trim()),
      () => {
        setOpen(false);
        void signOut();
      },
      false,
    );
  }
  return (
    <section className="panel stack" aria-label="Your account">
      <div>
        <h2>Your account</h2>
        <p>
          Remove your account to delete everything DayByDay keeps about you. This cannot be undone.
        </p>
      </div>
      <div className="actions">
        <button className="danger" disabled={busy} onClick={() => setOpen(true)}>
          <Trash2 />
          Remove my account
        </button>
      </div>
      {open && (
        <Dialog title="Remove my account" close={() => setOpen(false)}>
          <form className="stack" onSubmit={remove} autoComplete="off">
            <p>
              Your questions, planning data, activity, assistant connections, connected accounts,
              mail settings and backups are deleted at once. Download a backup first if you want a
              copy.
            </p>
            <label>
              Type {email} to confirm
              <input
                data-focus
                value={typed}
                disabled={busy}
                spellCheck={false}
                onChange={(event) => setTyped(event.target.value)}
              />
            </label>
            {error && <p role="alert">{error}</p>}
            <div className="actions">
              <button type="button" onClick={() => setOpen(false)}>
                Cancel
              </button>
              <button className="danger" type="submit" disabled={!ready || busy}>
                Remove my account
              </button>
            </div>
          </form>
        </Dialog>
      )}
    </section>
  );
}

export function PrivacySettings() {
  return (
    <>
      <PrivacyStatement />
      <p>
        The <a href="/terms">terms of service</a> also apply to your account.
      </p>
      <RemoveAccount />
    </>
  );
}
