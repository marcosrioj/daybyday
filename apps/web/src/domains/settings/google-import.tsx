import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { DatabaseBackup, Eye } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { message } from "../../platform/api";
import type { Schema } from "../../shared/types/contracts";

type Report = Schema["ImportReportDto"];
type Counts = Schema["ImportCountsDto"];

const rows: [string, keyof Counts][] = [
  ["Task lists", "taskLists"],
  ["Tasks", "tasks"],
  ["Subtasks", "subtasks"],
  ["Open tasks", "openTasks"],
  ["Events", "events"],
  ["Repeating series", "series"],
  ["Changed occurrences", "exceptions"],
];

function Counts({ report }: { report: Report }) {
  return (
    <table className="data">
      <caption className="sr-only">Records before and after the import</caption>
      <thead>
        <tr>
          <th scope="col">Records</th>
          <th scope="col">DayByDay before</th>
          <th scope="col">Google</th>
          <th scope="col">DayByDay after</th>
        </tr>
      </thead>
      <tbody>
        {rows.map(([label, key]) => (
          <tr key={key}>
            <th scope="row">{label}</th>
            <td>{report.before[key]}</td>
            <td>{report.google[key]}</td>
            <td>{report.after[key]}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

// Copies Google Tasks and Calendar into the local data. Running it again changes only what Google changed, and a
// record with edits made here is skipped. The preview runs the same steps and rolls them back.
export function GoogleImport() {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const [report, setReport] = useState<{ value: Report; preview: boolean }>();
  const status = useQuery({
    queryKey: ["sync-status"],
    queryFn: ({ signal }) => api.syncStatus(signal),
    staleTime: 15_000,
  });
  const counts = status.data;
  return (
    <section className="panel stack" aria-label="Import from Google">
      <div className="between">
        <div>
          <h2>Import from Google</h2>
          <p>
            Tasks and events live in DayByDay. Import copies your Google Tasks and Calendar here,
            keeping order, subtasks, repeats and completion. Edits made here reach Google only when
            Google sync is on.
          </p>
        </div>
      </div>
      {status.isError && <p role="alert">{message(status.error)}</p>}
      {counts && (
        <dl className="data">
          <div>
            <dt>Saved on this device only</dt>
            <dd>{counts.localOnly}</dd>
          </div>
          <div>
            <dt>Imported from Google</dt>
            <dd>{counts.synced}</dd>
          </div>
          <div>
            <dt>Changed here since import</dt>
            <dd>{counts.pendingPush}</dd>
          </div>
          {Number(counts.conflict) > 0 && (
            <div>
              <dt>In conflict</dt>
              <dd>{counts.conflict}</dd>
            </div>
          )}
        </dl>
      )}
      <div className="actions">
        <button
          disabled={busy}
          onClick={() =>
            void write(
              () => api.previewImport(),
              (value) => setReport({ value, preview: true }),
              false,
            )
          }
        >
          <Eye aria-hidden /> Preview import
        </button>
        <button
          className="primary"
          disabled={busy}
          onClick={() =>
            void write(
              () => api.importGoogle(),
              (value) => setReport({ value, preview: false }),
            )
          }
        >
          <DatabaseBackup aria-hidden /> Import from Google
        </button>
      </div>
      {error && <p role="alert">{error}</p>}
      {report && (
        <div className="stack" role="status">
          <h3>{report.preview ? "Preview · nothing was saved" : "Import complete"}</h3>
          <p>
            {report.value.created} created · {report.value.updated} updated ·{" "}
            {report.value.unchanged} unchanged · {report.value.skipped} skipped because they changed
            here
          </p>
          <Counts report={report.value} />
          {report.value.notes.length > 0 && (
            <ul>
              {report.value.notes.map((note) => (
                <li key={note}>{note}</li>
              ))}
            </ul>
          )}
        </div>
      )}
    </section>
  );
}
