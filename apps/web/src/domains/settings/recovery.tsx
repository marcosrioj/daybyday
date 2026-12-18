import { useState } from "react";
import { useLocale } from "../../providers/preferences";
import { ContextHint, Dialog } from "../../shared/ui/controls";
import type { BackupReport } from "../../shared/types/contracts";

export function Recovery({ data }: { data: BackupReport }) {
  const { stamp, intl } = useLocale();
  const [open, setOpen] = useState(false);
  const [selected, setSelected] = useState("");
  const completed = data.items.filter(
    (item) =>
      item.status === "completed" &&
      /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(item.id),
  );
  const id =
    completed.find((row) => row.id === selected)?.id ?? completed[0]?.id;
  return (
    <>
      <button onClick={() => setOpen(true)}>Rehearse recovery</button>
      {open && (
        <Dialog title="Rehearse recovery" close={() => setOpen(false)}>
          <div className="stack">
            <p>
              Run the commands from the project root. The rehearsal uses an
              isolated instance. The active database stays intact.
            </p>
            {id ? (
              <label>
                Local backup
                <select
                  value={id}
                  onChange={(e) => setSelected(e.target.value)}
                >
                  {completed.map((row) => (
                    <option key={row.id} value={row.id}>
                      {stamp(row.requestedUtc)} ·{" "}
                      {intl.formatNumber(row.sizeBytes ?? 0)} B · {row.id}
                    </option>
                  ))}
                </select>
              </label>
            ) : (
              <ContextHint>
                Create a backup or find its UUID in ./daybyday status.
              </ContextHint>
            )}
            <ol className="steps">
              <li>
                Verify the signature and file integrity.
                <code>./daybyday verify {id ?? "UUID"}</code>
              </li>
              <li>
                Replace the example path with the folder where you saved your
                recovery kit.
                <code>
                  ./daybyday restore --dry-run {id ?? "UUID"} --kit
                  "$HOME/DayByDay/kit"
                </code>
              </li>
              <li>
                Check the result in the terminal. Stop recovery if any check
                fails.
              </li>
            </ol>
            <ContextHint>
              This screen receives no recovery keys and does not record the
              rehearsal result. · docs/operations/recovery.md
            </ContextHint>
          </div>
        </Dialog>
      )}
    </>
  );
}
