import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { tableFeatures, createColumnHelper, useTable } from "@tanstack/react-table";
import { DatabaseBackup } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/vault";
import type { BackupReport } from "../../shared/types/contracts";
import { ContextHint, State, Status } from "../../shared/ui/controls";
import { Recovery } from "./recovery";

type Backup = BackupReport["items"][number];
const features = tableFeatures({});
const helper = createColumnHelper<typeof features, Backup>();

function History({ data }: { data: Backup[] }) {
  const { intl } = useLocale();
  const columns = useMemo(
    () =>
      helper.columns([
        helper.accessor("requestedUtc", {
          header: "Requested",
          cell: (cell) =>
            intl.formatDate(cell.getValue(), {
              dateStyle: "short",
              timeStyle: "short",
            }),
        }),
        helper.accessor("status", {
          header: "Status",
          cell: (cell) => <Status status={cell.getValue()} />,
        }),
        helper.accessor("sizeBytes", {
          header: "Bytes",
          cell: (cell) => {
            const size = cell.getValue();
            return size === null ? "—" : intl.formatNumber(size);
          },
        }),
      ]),
    [intl],
  );
  const table = useTable({ features, columns, data });

  return (
    <section className="panel">
      <h2 id="backup-history">Backup history</h2>
      {data.length === 0 ? (
        <p>Backup requests will appear here.</p>
      ) : (
        <div className="table-wrap" tabIndex={0} role="region" aria-labelledby="backup-history">
          <table aria-labelledby="backup-history">
            <thead>
              {table.getHeaderGroups().map((group) => (
                <tr key={group.id}>
                  {group.headers.map((header) => (
                    <th scope="col" key={header.id}>
                      <table.FlexRender header={header} />
                    </th>
                  ))}
                </tr>
              ))}
            </thead>
            <tbody>
              {table.getRowModel().rows.map((row) => (
                <tr key={row.id}>
                  {row.getAllCells().map((cell) => (
                    <td key={cell.id}>
                      <table.FlexRender cell={cell} />
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

function BackupSummary({ data }: { data: BackupReport }) {
  const { stamp } = useLocale();
  const last = data.items.find((item) => item.status === "completed" && item.completedUtc);
  const next = last?.completedUtc
    ? new Date(Date.parse(last.completedUtc) + data.hours * 3_600_000)
    : null;

  return (
    <>
      <dl className="data backup">
        <div>
          <dt>Folder on this computer</dt>
          <dd>{data.path}</dd>
        </div>
        <div>
          <dt>Last success</dt>
          <dd>{last?.completedUtc ? stamp(last.completedUtc) : "No record"}</dd>
        </div>
        <div>
          <dt>Next estimated backup</dt>
          <dd>{next ? stamp(next.toISOString()) : "After the first backup"}</dd>
        </div>
      </dl>
      {last && <p className="muted">Last successful backup ID · {last.id}</p>}
      {next && Date.now() > next.getTime() && <p className="notice">Backup overdue</p>}
    </>
  );
}

export function Backups() {
  const { api, write, busy, error } = useWrite();
  const query = useQuery({
    queryKey: ["backups"],
    queryFn: api.backups,
    refetchInterval: 5000,
  });
  const data = query.data;
  const inProgress = data?.items.some((item) => ["queued", "running"].includes(item.status));

  return (
    <State pending={query.isPending} error={query.isError} retry={query.refetch}>
      {data && (
        <>
          <section className="panel">
            <div className="between panel-heading">
              <div>
                <h2>Local backup</h2>
                <p>Automatic backups every {data.hours === 1 ? "hour" : data.hours + " hours"}.</p>
              </div>
              <div className="actions">
                <Recovery data={data} />
                <button
                  disabled={busy || inProgress}
                  className="primary"
                  onClick={() => void write(api.backup)}
                >
                  <DatabaseBackup aria-hidden="true" />
                  {busy || inProgress ? "In progress" : "Back up now"}
                </button>
              </div>
            </div>
            {error && <p role="alert">{error}</p>}
            <BackupSummary data={data} />
            <ContextHint>
              OneDrive is disconnected. Use your recovery kit in the terminal to check that you can
              restore the backup.
            </ContextHint>
          </section>
          <History data={data.items} />
        </>
      )}
    </State>
  );
}
