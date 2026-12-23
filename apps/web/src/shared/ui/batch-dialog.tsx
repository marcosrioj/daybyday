import { useState, type PropsWithChildren } from "react";
import type { Api, BatchOutcome } from "../../platform/api";
import { useWrite } from "../../providers/session";
import { Dialog } from "./controls";

// What one request changed, in words, with the operation that takes it back.
export type SavedChange = { label: string; kind: BatchOutcome["kind"]; operation: string };

type Props<T> = {
  title: string;
  action: string;
  rows: T[];
  describe: (row: T) => string;
  apply: (api: Api, rows: T[]) => Promise<BatchOutcome>;
  done: (count: number) => string;
  saved: (change: SavedChange) => void;
  close: (submitted: boolean) => void;
  changed: boolean;
  disabled?: boolean;
  danger?: boolean;
};
type Report<T> = { count: number; refused: { row: T; reason: string }[] };

function Names({ items }: { items: { name: string; reason?: string }[] }) {
  return (
    <ul className="batch-review">
      {items.map(({ name, reason }, index) => (
        <li key={index}>
          {name}
          {reason && <small>{reason}</small>}
        </li>
      ))}
    </ul>
  );
}

// Review several records, then change them in one request. Each is saved or refused alone, and what was saved can be
// undone at once.
export function BatchDialog<T>({
  title,
  action,
  rows,
  describe,
  apply,
  done,
  saved,
  close,
  changed,
  disabled,
  danger,
  children,
}: PropsWithChildren<Props<T>>) {
  const { api, write, busy, error } = useWrite();
  const [report, setReport] = useState<Report<T>>();
  const blocked = busy || changed || disabled || !rows.length;

  function submit() {
    if (blocked) return;
    void write(
      () => apply(api, rows),
      ({ kind, operation, problems }) => {
        const refused = rows
          .map((row, index) => ({ row, reason: problems[index] }))
          .filter(({ reason }) => reason);
        const count = rows.length - refused.length;
        if (count && operation) saved({ label: done(count), kind, operation });
        if (refused.length) setReport({ count, refused });
        else close(true);
      },
      false,
    );
  }

  if (report)
    return (
      <Dialog key="report" title="Review changes" close={() => close(true)}>
        <div className="stack">
          <p role="alert">
            {report.count} saved · {report.refused.length} not saved
          </p>
          <p>These stay as they were. Check them before trying again.</p>
          <Names
            items={report.refused.map(({ row, reason }) => ({ name: describe(row), reason }))}
          />
          <button data-focus onClick={() => close(true)}>
            Back to list
          </button>
        </div>
      </Dialog>
    );

  const names = <Names items={rows.map((row) => ({ name: describe(row) }))} />;
  return (
    <Dialog
      title={title}
      close={() => {
        if (!busy) close(false);
      }}
    >
      <div className="stack">
        <fieldset className="stack" disabled={busy}>
          {children}
        </fieldset>
        {!!rows.length &&
          (danger ? (
            names
          ) : (
            <details>
              <summary>Review changes ({rows.length})</summary>
              {names}
            </details>
          ))}
        {changed && !busy && (
          <p role="alert">The selection changed. Cancel and review the updated list.</p>
        )}
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button data-focus disabled={busy} onClick={() => close(false)}>
            Cancel
          </button>
          <button className={danger ? "danger" : "primary"} disabled={blocked} onClick={submit}>
            {busy ? (danger ? "Deleting…" : "Saving…") : action + " (" + rows.length + ")"}
          </button>
        </div>
      </div>
    </Dialog>
  );
}
