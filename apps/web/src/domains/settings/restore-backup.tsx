import { useState, type FormEvent } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useWrite } from "../../providers/session";
import { useLocale } from "../../providers/preferences";
import type { Backup } from "../../shared/types/contracts";
import { Dialog } from "../../shared/ui/controls";
import { stillReviewing } from "./settings-route";

export function RestoreBackup({
  backup,
  replacesOldest,
  close,
  restored,
}: {
  backup: Backup;
  // True when the list is at the user's limit, so the safety copy takes the place of the oldest other backup.
  replacesOldest: boolean;
  close: () => void;
  restored: () => void;
}) {
  const { intl } = useLocale();
  const cache = useQueryClient();
  const { api, write, busy, error } = useWrite();
  const [confirmation, setConfirmation] = useState("");
  const confirmed = confirmation === "RESTORE";

  function restore(event: FormEvent) {
    event.preventDefault();
    if (!confirmed || busy || !stillReviewing("backups", "restore", backup.id)) return;
    void write(
      () => api.restoreBackup(backup.id, confirmation),
      () => {
        // Clear cached records before a different revision is opened on another screen.
        for (const key of ["questions", "question", "question-tags", "activity"])
          void cache.resetQueries({ queryKey: [key] });
        restored();
      },
      false,
    );
  }
  return (
    <Dialog
      title="Restore database?"
      close={() => {
        if (!busy) close();
      }}
    >
      <form className="stack" onSubmit={restore}>
        <div>
          <h3>
            Backup from{" "}
            {intl.formatDate(backup.createdUtc, { dateStyle: "medium", timeStyle: "long" })}
          </h3>
          <p>DayByDay saves a safety copy of your current data before replacing these records.</p>
        </div>
        <dl className="data backup-counts">
          <div>
            <dt>Questions</dt>
            <dd>{backup.questions}</dd>
          </div>
          <div>
            <dt>Tags</dt>
            <dd>{backup.tags}</dd>
          </div>
          <div>
            <dt>Activity entries</dt>
            <dd>{backup.activity}</dd>
          </div>
          <div>
            <dt>Settings</dt>
            <dd>{backup.hasSettings ? "Included" : "Not included"}</dd>
          </div>
        </dl>
        <p className="notice">
          {backup.hasSettings
            ? "Restoring replaces your questions, tags, tasks, events, activity and AI choices for Messages, and your rules for assistants if this backup has them. OpenAI reads the messages of an account only if you allow that now."
            : "Restoring replaces your questions, tags, tasks, events and activity. Your current choices for Messages and rules for assistants stay unchanged."}{" "}
          Your messages, connected accounts and assistants stay as they are.
        </p>
        {replacesOldest && (
          <p className="notice" role="note">
            You have reached your backup limit. To make room for the safety copy, DayByDay deletes
            your oldest other backup when you restore. The backup you are restoring is kept.
          </p>
        )}
        <label>
          Type RESTORE to confirm
          <input
            data-focus
            autoComplete="off"
            spellCheck={false}
            readOnly={busy}
            value={confirmation}
            onChange={(event) => setConfirmation(event.currentTarget.value)}
          />
        </label>
        {error && <p role="alert">{error}</p>}
        {busy && <p role="status">Saving a safety copy and restoring the database…</p>}
        <div className="actions">
          <button type="button" disabled={busy} onClick={close}>
            Cancel
          </button>
          <button type="submit" disabled={busy || !confirmed} className="danger">
            Restore database
          </button>
        </div>
      </form>
    </Dialog>
  );
}
