import { useState, type PropsWithChildren } from "react";
import { toast } from "sonner";
import type { Api } from "../../platform/api";
import { useWrite } from "../../providers/session";
import { runBatch, type BatchResult } from "../lib/batch";
import { Dialog } from "./controls";

type Props<T> = {
  title: string;
  action: string;
  rows: T[];
  describe: (row: T) => string;
  apply: (api: Api, row: T) => Promise<unknown>;
  close: (submitted: boolean) => void;
  changed: boolean;
  disabled?: boolean;
};

export function BatchDialog<T>({
  title,
  action,
  rows,
  describe,
  apply,
  close,
  changed,
  disabled,
  children,
}: PropsWithChildren<Props<T>>) {
  const { api, write, busy, error } = useWrite();
  const [progress, setProgress] = useState(0);
  const [report, setReport] = useState<BatchResult<T>>();
  const blocked = busy || changed || disabled || !rows.length;

  function submit() {
    if (blocked) return;
    const review = location.hash;
    let index = 0;
    void write(
      () =>
        runBatch(rows, (row) => {
          if (location.hash !== review) throw new Error("Review closed");
          setProgress(++index);
          return apply(api, row);
        }),
      (result) => {
        if (result.failed.length) setReport(result);
        else {
          toast.success("Changes saved (" + result.saved + ")");
          close(true);
        }
      },
      false,
    );
  }

  function names(items: T[]) {
    return (
      <ul className="batch-review">
        {items.map((row, index) => (
          <li key={index}>{describe(row)}</li>
        ))}
      </ul>
    );
  }

  if (report)
    return (
      <Dialog key="report" title="Review changes" close={() => close(true)}>
        <div className="stack">
          <p role="alert">
            {report.saved} saved · {report.failed.length} unconfirmed
          </p>
          <p>
            {report.interrupted ? "The batch stopped early. " : ""}
            Refresh and check these records before trying again.
          </p>
          {names(report.failed)}
          <button data-focus onClick={() => close(true)}>
            Back to list
          </button>
        </div>
      </Dialog>
    );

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
        {!!rows.length && (
          <details>
            <summary>Review changes ({rows.length})</summary>
            {names(rows)}
          </details>
        )}
        {changed && !busy && (
          <p role="alert">The selection changed. Cancel and review the updated list.</p>
        )}
        {error && <p role="alert">{error}</p>}
        <div className="actions">
          <button data-focus disabled={busy} onClick={() => close(false)}>
            Cancel
          </button>
          <button className="primary" disabled={blocked} onClick={submit}>
            {busy
              ? "Saving " + progress + " of " + rows.length + "…"
              : action + " (" + rows.length + ")"}
          </button>
        </div>
      </div>
    </Dialog>
  );
}
