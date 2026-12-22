import { useState, type FormEvent } from "react";
import { Trash2 } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { ContextHint, Dialog } from "../../shared/ui/controls";

// Plain-language description of what this installation keeps. It does not need a session, so it also opens from the
// sign-in page. The owner runs this installation, so the page says plainly what the owner can and cannot see.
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
        DayByDay runs on one person’s computer. That person, the owner, decides who can sign in.
        There is no advertising, no analytics and no tracking cookie. For any question about your
        information, ask the owner.
      </p>
      <h3>What it keeps about you</h3>
      <ul>
        <li>
          Your Google account email and Google’s ID for you, when you joined and when you last
          signed in.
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
          If you connect Google: a Google token for your account, kept encrypted. If you allow
          Gmail: your sorting settings, recent message IDs and notifications.
        </li>
        <li>If you add an OpenAI key: the key and your model choice. Backups you create.</li>
      </ul>
      <h3>What leaves this installation</h3>
      <ul>
        <li>
          Google receives your sign-in and, when you connect it, your Tasks, Calendar and Gmail
          requests, under permissions you approve.
        </li>
        <li>
          If you turn on email sorting, DayByDay reads each new inbox message and sends its sender,
          recipients, subject and up to 12,000 characters of text to OpenAI, using your own OpenAI
          key, to decide whether it becomes a task or an event. It does not keep the message. The
          activity log can keep message IDs, subjects and the text of mail you send or change
          through an assistant.
        </li>
        <li>
          Your browser reaches this installation through the connection the owner chose, for example
          a Cloudflare tunnel. That provider can see that traffic exists.
        </li>
      </ul>
      <h3>What the owner can see</h3>
      <p>
        The People page shows the owner your email, when you joined and when you last signed in. The
        application never shows your questions, tasks, mail or activity to the owner or to other
        members. The owner does run the computer and the database, so they can read files and
        backups on it. Your Google token is encrypted with a key kept on the same computer, which
        protects a copied database but not an administrator of that computer. Your OpenAI key is
        kept the same way, encrypted in the database with that key. Only share what you are
        comfortable with the owner being able to reach.
      </p>
      <h3>Keeping, copying and deleting</h3>
      <ul>
        <li>
          Your information stays until you or the owner remove your account. The history of your
          changes, which keeps the text you overwrote so that you can undo, is deleted after 180
          days. Your questions, tasks and events stay.
        </li>
        <li>
          <strong>Remove my account</strong> in this section deletes your questions, planning data,
          activity, connections, Google token, Gmail files, OpenAI key and backups. The owner can
          also remove you from People.
        </li>
        <li>
          Copies the owner made of the whole database, or that you downloaded, stay until they are
          deleted. Removing your account does not revoke access at Google or OpenAI. Remove DayByDay
          there too if you want that.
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
        The owner can close sign-up or limit how many people join and how much each person keeps.
        This installation has not had an outside security review, and the owner may stop it at any
        time.
      </p>
    </article>
  );
}

// A member removes their own account and everything it owns. The owner's account is the installation itself.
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
              Your questions, planning data, activity, assistant connections, Google token, Gmail
              files, OpenAI key and backups are deleted at once. Download a backup first if you want
              a copy.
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
  const { session } = useSession();
  return (
    <>
      <PrivacyStatement />
      {session.role === "member" && <RemoveAccount />}
      {session.role !== "member" && (
        <ContextHint>
          The owner’s account is this installation, so it is not removed here. Members can remove
          their own account from this page.
        </ContextHint>
      )}
    </>
  );
}
