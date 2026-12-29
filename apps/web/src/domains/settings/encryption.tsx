import { useState } from "react";
import { KeyRound } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { Encryption } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { unavailable } from "./encryption-notice";
import { stillReviewing } from "./settings-route";
import { useEncryption } from "./use-encryption";

const review = ["encryption", "change"];

// The key of the user. DayByDay makes it at random and never shows it, so there is nothing to type, remember or lose.
function YourKey({ state }: { state: Encryption }) {
  const { path, navigate } = useRoute();
  const { stamp } = useLocale();
  const { api, write, busy, error } = useWrite();
  const [done, setDone] = useState(false);
  const { encrypted, available, changedUtc, nextChangeUtc } = state;
  const allowed = available && !nextChangeUtc;
  const reviewing = path[1] === review[1] && path.length === 2;
  const action = encrypted ? "Change key" : "Create key";
  const close = () => navigate(["encryption"], true);
  function change() {
    if (busy || !allowed || !stillReviewing(...review)) return;
    void write(
      api.changeEncryptionKey,
      () => {
        setDone(true);
        close();
      },
      false,
    );
  }
  return (
    <section className="panel stack" aria-label="Your encryption key">
      <div className="between">
        <div>
          <h2>Your encryption key</h2>
          <p>
            {encrypted
              ? "Your questions and answers are encrypted with a random key that belongs to your account alone."
              : "Your questions and answers are kept as plain text. Create your key and DayByDay encrypts every one of them, also those you already have."}
          </p>
        </div>
        <span className={!available ? "badge red" : encrypted ? "badge green" : "badge amber"}>
          {!available ? "Unavailable" : encrypted ? "On" : "Off"}
        </span>
      </div>
      {!available && <p role="alert">{unavailable}</p>}
      {encrypted && (
        <dl className="data">
          <div>
            <dt>Last change</dt>
            <dd>
              {changedUtc ? (
                <time dateTime={changedUtc}>{stamp(changedUtc)}</time>
              ) : (
                "Never. This is the key your account started with."
              )}
            </dd>
          </div>
          <div>
            <dt>Next change</dt>
            <dd>
              {nextChangeUtc ? (
                <>
                  From <time dateTime={nextChangeUtc}>{stamp(nextChangeUtc)}</time>
                </>
              ) : (
                "Any time"
              )}
            </dd>
          </div>
        </dl>
      )}
      {done && (
        <p role="status" className="notice">
          Done. Your questions and answers are encrypted with your new key.
        </p>
      )}
      <div className="actions">
        <button
          className={encrypted ? undefined : "primary"}
          disabled={!allowed || busy}
          onClick={() => {
            setDone(false);
            navigate(review);
          }}
        >
          <KeyRound aria-hidden />
          {action}
        </button>
      </div>
      <ContextHint>
        You can change your key once a month. DayByDay makes the new one and never shows it, so you
        have nothing to type or remember.
      </ContextHint>
      {reviewing && allowed && (
        <Dialog
          title={encrypted ? "Change your key?" : "Create your key?"}
          close={() => {
            if (!busy) close();
          }}
        >
          <div className="stack">
            <p>
              {encrypted
                ? "DayByDay opens your questions, answers, their history and your activity log with the key you have, encrypts them again with a new one and deletes the old key."
                : "DayByDay makes your key and encrypts your questions, answers, their history, your activity log and the backups saved here."}{" "}
              Nothing is lost, and your assistants work as before.
            </p>
            <p>
              It usually takes a few seconds. Your pages and assistants wait until it ends. You can
              do it again in one month.
            </p>
            {error && <p role="alert">{error}</p>}
            {busy && <p role="status">Encrypting your questions and answers…</p>}
            <div className="actions">
              <button data-focus disabled={busy} onClick={close}>
                Cancel
              </button>
              <button className="primary" disabled={busy} onClick={change}>
                <KeyRound aria-hidden />
                {action}
              </button>
            </div>
          </div>
        </Dialog>
      )}
    </section>
  );
}

// What the key protects and what it does not. Keep it true: the privacy statement and the security guide say the same.
function Protection() {
  return (
    <section className="panel stack" aria-label="What is encrypted">
      <div>
        <h2>What is encrypted</h2>
        <p>
          With your key, the database and its copies hold only encrypted text (AES-256-GCM) in place
          of these:
        </p>
      </div>
      <ul>
        <li>Your questions and answers, with their history</li>
        <li>Your text messages, and the names and phone numbers in them</li>
        <li>The details and the changes in your activity log, also those of tasks and events</li>
        <li>The backups that DayByDay keeps for you</li>
      </ul>
      <h3>What is not</h3>
      <ul>
        <li>Tags and dates, and how many questions you have and how long they are</li>
        <li>Your tasks, events and attached files</li>
        <li>When a text message was sent, how far it came and which task or event it is about</li>
        <li>A backup after you download it, and copies made before you had a key</li>
      </ul>
      <h3>Who can read them</h3>
      <p>
        You, and the assistants you approve under MCP access. DayByDay encrypts and opens the text
        for them, so they need nothing new.
      </p>
      <p>
        No admin page shows them, and the database alone does not open them. The keys of all users
        are encrypted with a key that this installation keeps outside the database. Someone who
        controls the server and has that key could still open them, so keep passwords and codes out
        of your answers.
      </p>
    </section>
  );
}

export function EncryptionSettings() {
  const query = useEncryption();
  return (
    <>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        {query.data && <YourKey state={query.data} />}
      </State>
      <Protection />
    </>
  );
}
