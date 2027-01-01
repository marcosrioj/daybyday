import { useState, type FormEvent } from "react";
import { Trash2 } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { Dialog } from "../../shared/ui/controls";

// Plain-language description of what this installation keeps. It does not need a session, so it also opens at
// /privacy for anyone. The build writes it into that page (vite.config.ts), so it must render without a browser.
export function PrivacyStatement() {
  return (
    <article className="panel stack" aria-labelledby="privacy-title">
      <div>
        <h2 id="privacy-title">Privacy statement</h2>
        <p>
          Last updated January 1, 2027. This is the privacy policy of the DayByDay application at
          this address. It says what information DayByDay accesses, including Google user data, how
          it uses, stores, protects and shares that information, and how you delete it.
        </p>
      </div>
      <h3>Who runs it</h3>
      <p>
        DayByDay is a planner for tasks, events, questions and messages. Whoever installed it at
        this address runs its computer and its database and is responsible for your information.
        Admins manage accounts and settings. For any question or request about your information,
        write to the support email that Google shows when you select the name of the app on its
        sign-in or permission page.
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
          you gave them and whether DayByDay is your central memory for each one. When a message
          creates or changes a task or event, the activity entry keeps the message ID, decisions,
          times and any AI model and instruction version used. These details can remain after you
          delete the message.
        </li>
        <li>The rules you write for your assistants under Settings, MCP access.</li>
        <li>
          If you connect an account under Integrations: an access token for it, kept encrypted. If
          you allow mail: your choices for that mailbox, what the last look at new email came to,
          and notifications.
        </li>
        <li>
          If you let DayByDay save the email of a mailbox: the text, subject, people, times and file
          names of each email, what DayByDay did with it, and its links to your tasks and events.
          Email and drafts that you write from DayByDay are saved in any case.
        </li>
        <li>
          If you use text messages: the number of your phone and your choices, your first and last
          name for messages to other people, the numbers you text and those that text you with the
          names you gave them, the records of what you and they agreed to or refused and of the
          responsibility that you took, and the messages with how far each one came.
        </li>
        <li>Backups you create.</li>
      </ul>
      <h3>Google user data it accesses, and why</h3>
      <p>
        DayByDay reaches your Google account only after you approve it on Google’s own page. It
        never sees your Google password. Signing in and connecting your account are separate steps,
        and the mail permissions are optional.
      </p>
      <ul>
        <li>
          <strong>Sign-in.</strong> Your email address and your Google account ID, to create your
          account and recognize you.
        </li>
        <li>
          <strong>Google Tasks.</strong> Your task lists and tasks: titles, notes, links, due dates
          and status. They are copied to DayByDay, and your changes in DayByDay are copied back.
        </li>
        <li>
          <strong>Google Calendar.</strong> The events you own in your main calendar: titles, times,
          descriptions, places, links, reminders and the names, addresses and replies of guests.
          They are copied to DayByDay, and your changes to events are copied back.
        </li>
        <li>
          <strong>Reading Gmail.</strong> Messages, their senders, recipients, subjects, text and
          attachments. New messages are read when you let DayByDay save them or let OpenAI find
          tasks and events in them, and earlier ones when you let DayByDay copy them. A file or a
          message is also read when you open it in Messages or an assistant you approved asks for
          it.
        </li>
        <li>
          <strong>Sending with Gmail.</strong> Sends, answers or forwards a message when you do that
          in Messages or ask for it through an assistant you approved. If you turn on an email
          reminder, it goes from your own address to yourself, and what you answer to it can go to
          the person you mean, if you turn that on as well.
        </li>
        <li>
          <strong>Organizing Gmail.</strong> Changes drafts, labels, stars, archive, spam and read
          status, and moves messages to Trash, when you do that in Messages or ask for it through an
          assistant you approved. DayByDay cannot delete mail permanently.
        </li>
      </ul>
      <p>
        Your mailbox stays at Google, and reading a message in DayByDay changes nothing there.
        DayByDay keeps a copy of its email only after you choose <strong>Save new email</strong> for
        that mailbox under Settings, Messages, and of earlier email only after you choose{" "}
        <strong>Copy earlier email</strong>. The files of an email stay at Google. Those that you
        attach here are kept, encrypted, until your email is sent or your draft is deleted. If you
        let OpenAI look for tasks and events without saving email, DayByDay keeps the ID of each
        message and what came of it, and none of its content.
      </p>
      <p>
        A task or event made from an email keeps the sender, the subject, a short summary, the link
        of a meeting, the ID of the message and a link to it. The activity log can keep the subject
        and text of email that you send or change.
      </p>
      <h3>Text messages</h3>
      <p>
        Text messages are optional, and not every installation has them. You agree to each kind on
        its own under Settings, Messages, SMS, and can end it there at any time.
      </p>
      <ul>
        <li>
          DayByDay sees only what someone texts to its service number. It keeps each text for the
          person whose number that is, whoever wrote it, except from somebody they blocked. It does
          not open or keep pictures and files. It has no app on your phone and cannot see your
          contacts, your calls or your other messages.
        </li>
        <li>
          A message to another person is yours. It starts with your first and last name. You approve
          it on the page or through an assistant that you allowed to send texts, or answer from your
          own phone, where what you write goes to the person who waits for it. The person agreed to
          your messages in writing. Where this installation allows it, you can take the
          responsibility for texting people who did not agree, and DayByDay records when you did. A
          STOP from any phone ends the messages to it at once, and nobody but the owner of that
          phone can undo it.
        </li>
        <li>
          Text messages are not encrypted on their way. Never text a password, a payment card or a
          private health matter.
        </li>
        <li>
          Phone numbers and messages are never sold, and never used for advertising or to train
          artificial intelligence.
        </li>
      </ul>
      <h3>Limits on the use of Google user data</h3>
      <p>
        DayByDay’s use and transfer to any other app of information received from Google APIs will
        adhere to the{" "}
        <a href="https://developers.google.com/terms/api-services-user-data-policy">
          Google API Services User Data Policy
        </a>
        , including the Limited Use requirements.
      </p>
      <ul>
        <li>It is used only to provide the features described here, which you see and control.</li>
        <li>
          It is never sold, and never used for advertising, to build profiles or to decide about
          credit or loans.
        </li>
        <li>
          DayByDay does not use data from Google Workspace APIs to develop, improve or train
          generalized or non-personalized artificial intelligence or machine learning models.
        </li>
        <li>
          Nobody reads it, unless you agree to it for specific content, it is needed for security or
          to fix abuse, or the law requires it.
        </li>
      </ul>
      <h3>Who receives it</h3>
      <p>DayByDay shares your information only in these cases:</p>
      <ul>
        <li>
          <strong>Your provider,</strong> such as Google, receives your sign-in and, when you
          connect it, your task, calendar and mail requests, under permissions you approve.
        </li>
        <li>
          <strong>OpenAI,</strong> only for a mailbox or a phone that you allow under Settings,
          Messages, AI, and only for what you turn on there: to understand what a reply answers, and
          to find tasks and events in new messages. For email, DayByDay sends the sender, the
          visible recipients, the date, the subject and up to 12,000 characters of new text, with up
          to 6,000 characters of what the email quotes or forwards. It never sends files, hidden
          recipients or automatic mail, such as calendar notices and newsletters. For text messages,
          it sends what you and other people text to the service number, with the name of the
          writer, and never a STOP. With both go the last messages of the conversation, and the
          titles, times and places of the tasks and events that it can be about. DayByDay adds no
          phone number, and takes out codes and passwords that it recognizes. A task or an event
          that you have changes only after your yes, or when you answer a reminder yourself.
          DayByDay uses the one OpenAI key of this installation, asks OpenAI not to store the answer
          and does not allow the text to be used to train models.
        </li>
        <li>
          <strong>Twilio,</strong> only if this installation uses it for text messages. It receives
          the phone numbers and the whole text of every message to and from the service number, and
          gives it to the phone companies. It also texts the one-time code that proves your phone.
          Twilio is a company in the United States. It and the phone companies can read a text
          message, may check it for abuse, and keep it under their own policies.
        </li>
        <li>
          <strong>Assistants you connect</strong> receive what they read through the permissions you
          gave them, and the rules you write for them. What one of them saves in your questions and
          answers can be read by every other one that you let read them. Their own privacy policies
          apply to it. Disconnect them under Settings, MCP access.
        </li>
        <li>
          <strong>The network service</strong> that the host uses, for example a Cloudflare tunnel,
          carries the traffic between your browser and this installation, and could technically read
          it.
        </li>
        <li>Authorities, when the law requires it.</li>
      </ul>
      <h3>What others can see</h3>
      <p>
        The People page shows admins your email, your role, when you joined and when you last signed
        in. The SMS page shows them which service number you have, with counts, costs and delivery
        problems of the whole installation. The application never shows your questions, tasks,
        messages or activity to anyone else, admins included, and neither your phone number nor the
        people you write to. With the key of your account, your questions, answers, messages and
        activity log are encrypted in the database, so nobody reads them there or in a copy of it.
        Whoever runs the computer is technically able to reach everything else on it. By using the
        key that the computer keeps outside the database, that person could also open the encrypted
        text. Only share what you are comfortable with them being able to reach.
      </p>
      <h3>How it is protected</h3>
      <ul>
        <li>All traffic to DayByDay and to the providers uses encrypted connections (HTTPS).</li>
        <li>
          Your questions and answers with their history, your messages with the names, addresses and
          phone numbers in them, the details and changes in your activity log, and the backups kept
          here are encrypted (AES-256-GCM). DayByDay opens them only to answer you and the
          assistants you approved. The key of your account is random, belongs to nobody else, and
          you can change it once a month under Settings, Encryption. An account that is older than
          this protection is encrypted when you create its key there.
        </li>
        <li>
          The tokens that open your connected accounts are encrypted too. They are never sent to
          your browser or to an assistant.
        </li>
        <li>
          All these keys are encrypted with one key that is kept outside the database. This protects
          a copied database, but not against an administrator of that computer.
        </li>
        <li>
          Every record belongs to one account, and each request reaches only the records of the
          person who signed in.
        </li>
        <li>
          Tags, dates, tasks, events and attached files are not separately encrypted, and neither is
          a backup that you download, or when a message was sent, which of your accounts it belongs
          to and which task or event it is about. This installation has not had an outside security
          review.
        </li>
      </ul>
      <h3>Keeping, copying and deleting</h3>
      <ul>
        <li>
          Your information, including tasks and events copied from Google, stays until you delete it
          or your account is removed. The history of your changes, which keeps the text you
          overwrote so that you can undo, is deleted after 180 days.
        </li>
        <li>
          A conversation in Messages is deleted a number of days after its last change, 180 unless
          an admin sets another one. The page where you agree to saving email shows it, and so do
          the SMS settings. If a conversation has no linked task or event, incoming texts and email
          are deleted here 7 days after AI sorts them, including suggestions awaiting review. You
          can change that period and delete the saved email of a mailbox under Settings, Messages.
          Neither changes your mailbox. The number or address of a person is deleted with their last
          conversation, unless they agreed to your messages or you blocked them. A phone that you
          disconnect and a person that you remove are deleted after the same time. The records of
          who agreed or refused, and of the responsibility that you took, stay as long as your
          account, because they show why a message was allowed. They hold no name and no number,
          except what you write in the note yourself.
        </li>
        <li>
          <strong>Disconnect</strong> under Settings, Integrations deletes the saved access to your
          account at once and stops sync and mail. The records and the email already copied stay
          until you delete them, and email no longer than a conversation does.
        </li>
        <li>
          <strong>Remove my account</strong> under Settings, Privacy deletes your questions,
          planning data, activity, messages with your phone and the people in them, assistant
          connections and rules, access tokens and backups. Your mailbox keeps its email. An admin
          can also remove you from People, and you can ask for it at the support email.
        </li>
        <li>
          That a phone opted out by text stays on record without a name, an account or the number
          itself, only as a code made from it. Without this, someone could text that phone again.
        </li>
        <li>
          Removing your account does not revoke the permission at your provider. For Google, remove
          DayByDay under{" "}
          <a href="https://myaccount.google.com/connections">Google Account connections</a>.
        </li>
        <li>
          Copies of the whole database that the host keeps, or that you downloaded, stay until they
          are deleted.
        </li>
        <li>
          To keep a copy of your own data, choose <strong>Create backup</strong> in Backups and
          download it. The downloaded file is not encrypted, so keep it in a private place. It holds
          no messages, phone numbers or consents, only your choices for Messages.
        </li>
      </ul>
      <h3>Cookies and your browser</h3>
      <p>
        DayByDay sets one sign-in cookie and one anti-forgery cookie, both needed to keep you signed
        in safely. Your theme and page-size choices stay in your browser. There is no advertising,
        no analytics and no tracking cookie.
      </p>
      <h3>Limits and changes</h3>
      <p>
        Admins can close sign-up or limit how many people join and how much each person keeps.
        Whoever runs this installation may stop it at any time. When this policy changes, the date
        at the top changes. If DayByDay starts to use Google user data in a new way, it asks for
        your agreement first.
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
              Your questions, planning data, activity, messages, assistant connections and rules,
              connected accounts and backups are deleted at once. Download a backup first if you
              want a copy. It holds no messages.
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
