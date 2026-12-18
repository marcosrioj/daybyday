import { SecondFactor } from "../security/second-factor";
import { Connections } from "./connections";
import { McpAccess } from "./mcp-access";
import { Recovery } from "./recovery";
import { useState, useMemo, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  tableFeatures,
  createColumnHelper,
  useTable,
} from "@tanstack/react-table";
import { DatabaseBackup, Globe, LockKeyhole, Shield } from "lucide-react";
import { useVault, useWrite } from "../../providers/vault";
import { useLocale } from "../../providers/preferences";
import { SettingsLayout } from "../../shared/layout/page-layouts";
import {
  ContextHint,
  State,
  Status,
  ZonePicker,
} from "../../shared/ui/controls";
import type { BackupReport } from "../../shared/types/contracts";

type Copy = BackupReport["items"][number];
const features = tableFeatures({});
const helper = createColumnHelper<typeof features, Copy>();
function History({ data }: { data: Copy[] }) {
  const { intl } = useLocale();
  const columns = useMemo(
    () =>
      helper.columns([
        helper.accessor("requestedUtc", {
          header: "Request",
          cell: (cell) =>
            intl.formatDate(cell.getValue(), {
              dateStyle: "short",
              timeStyle: "short",
            }),
        }),
        helper.accessor("status", {
          header: "State",
          cell: (cell) => <Status status={cell.getValue()} />,
        }),
        helper.accessor("sizeBytes", {
          header: "Bytes",
          cell: (cell) =>
            cell.getValue() === null
              ? "—"
              : intl.formatNumber(cell.getValue()!),
        }),
      ]),
    [intl],
  );
  const table = useTable({ features, columns, data });
  return (
    <table>
      <thead>
        {table.getHeaderGroups().map((group) => (
          <tr key={group.id}>
            {group.headers.map((header) => (
              <th key={header.id}>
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
  );
}
function Backups() {
  const { stamp } = useLocale();
  const { api, write, busy, error } = useWrite();
  const query = useQuery({
    queryKey: ["backups"],
    queryFn: api.backups,
    refetchInterval: 5000,
  });
  const data = query.data;
  const last = data?.items.find(
    (i) => i.status === "completed" && i.completedUtc,
  );
  const next =
    data && last?.completedUtc
      ? new Date(Date.parse(last.completedUtc) + data.hours * 3600000)
      : null;
  const inProgress = data?.items.some((i) =>
    ["queued", "running"].includes(i.status),
  );
  return (
    <State
      pending={query.isPending}
      error={query.isError}
      retry={query.refetch}
    >
      {data && (
        <section className="stack">
          <h2>
            <DatabaseBackup />
            Local backup
          </h2>
          <p>
            Folder on this computer
            <br />
            <strong>{data.path}</strong>
          </p>
          <p>
            Last success ·{" "}
            {last?.completedUtc ? stamp(last.completedUtc) : "No record"}
          </p>
          {last && <small>{last.id}</small>}
          <p>
            Next estimated backup ·{" "}
            {next ? stamp(next.toISOString()) : "After the first backup"} (
            {data.hours} h)
          </p>
          {next && Date.now() > +next && (
            <span className="danger">Backup overdue</span>
          )}
          <button
            disabled={busy || inProgress}
            className="primary"
            onClick={() => void write(api.backup)}
          >
            {inProgress ? "In progress" : "Back up now"}
          </button>
          {error && <p role="alert">{error}</p>}
          <ContextHint>
            OneDrive disconnected. Use your recovery kit in the terminal to
            check that you can restore the backup.
          </ContextHint>
          <Recovery data={data} />
          <History data={data.items} />
        </section>
      )}
    </State>
  );
}
function Security() {
  const { idleMinutes, changed } = useVault();
  const [mismatch, setMismatch] = useState(false);
  const { api, write, busy, error } = useWrite();
  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const fields = new FormData(form);
    const passphrase = String(fields.get("current"));
    const newPassphrase = String(fields.get("next")) || passphrase;
    if (fields.get("next") !== fields.get("repeat")) {
      setMismatch(true);
      form.querySelector<HTMLInputElement>('input[name="repeat"]')?.focus();
      return;
    }
    setMismatch(false);
    void write(
      () =>
        api.change({
          passphrase,
          newPassphrase,
          idleMinutes: Number(fields.get("idle")),
        }),
      changed,
      false,
    );
    form.reset();
  }
  return (
    <section className="stack">
      <h2>
        <Shield />
        Security
      </h2>
      <form autoComplete="off" className="stack" onSubmit={submit}>
        <label>
          Idle minutes
          <input
            type="number"
            name="idle"
            min={1}
            max={60}
            step={1}
            defaultValue={idleMinutes}
            required
          />
        </label>
        <label>
          Current passphrase
          <input
            type="password"
            name="current"
            autoComplete="current-password"
            required
            minLength={16}
            maxLength={256}
          />
        </label>
        <label>
          Optional new passphrase
          <input
            type="password"
            name="next"
            autoComplete="new-password"
            minLength={16}
            maxLength={256}
          />
        </label>
        <label>
          Repeat the new passphrase
          <input
            type="password"
            name="repeat"
            autoComplete="new-password"
            minLength={16}
            maxLength={256}
            aria-invalid={mismatch}
          />
        </label>
        {mismatch && <p role="alert">The passphrases must match.</p>}
        <ContextHint>
          Use at least 16 characters. The session will end. Earlier backups
          retain the old passphrase.
        </ContextHint>
        {error && <p role="alert">{error}</p>}
        <button disabled={busy} className="primary">
          <LockKeyhole />
          Save and lock
        </button>
      </form>
    </section>
  );
}
export function Settings({ backup = false }: { backup?: boolean }) {
  const { zone, setZone } = useLocale();
  const [tab, setTab] = useState(backup ? 2 : 0);
  const tabs = [
    "Preferences",
    "Security",
    "Backups",
    "Integrations",
    "MCP access",
  ];
  return (
    <SettingsLayout
      nav={tabs.map((item, i) => (
        <button
          key={item}
          aria-current={i === tab ? "page" : undefined}
          onClick={() => setTab(i)}
        >
          {item}
        </button>
      ))}
    >
      {tab === 0 && (
        <section className="stack">
          <h2>
            <Globe />
            Preferences
          </h2>
          <ZonePicker zone={zone} onChange={setZone} />
          <ContextHint>
            Preferences stay in this browser. Each routine has its own time
            zone.
          </ContextHint>
          <p>Press Ctrl + K or ⌘ + K to search. Use Esc to close dialogs.</p>
        </section>
      )}
      {tab === 1 && (
        <>
          <Security />
          <SecondFactor />
        </>
      )}
      {tab === 2 && <Backups />}
      {tab === 3 && <Connections />}
      {tab === 4 && <McpAccess />}
    </SettingsLayout>
  );
}
