import { useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { DatabaseBackup, Download, RefreshCw, RotateCcw, Upload } from "lucide-react";
import { message } from "../../platform/api";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import { useRoute } from "../../shared/lib/route";
import type { Backup } from "../../shared/types/contracts";
import { IconButton } from "../../shared/ui/controls";
import { ListPagination, usePageSize, usePageTarget } from "../../shared/ui/pagination";
import { EncryptionNote } from "./encryption-notice";
import { RestoreBackup } from "./restore-backup";

// The host stores at most 100 summaries. Resolve restore links across pages without fetching files.
const indexLimit = 100;
const pagePath = (page: number) => (page > 0 ? ["backups", "page", String(page + 1)] : ["backups"]);
const sources = new Map([
  ["manual", "Manual"],
  ["upload", "Uploaded"],
  ["safety", "Safety copy"],
]);

function BackupSummary({ backup }: { backup: Backup }) {
  const { intl } = useLocale();
  const date = (value: string) =>
    intl.formatDate(value, { dateStyle: "medium", timeStyle: "medium" });
  const count = (n: number | string, label: string) =>
    intl.formatNumber(Number(n)) + " " + label + (Number(n) === 1 ? "" : "s");
  const bytes = Number(backup.sizeBytes);
  const unit = bytes >= 1024 * 1024 ? "MiB" : "KiB";
  const size = intl.formatNumber(bytes / (unit === "MiB" ? 1024 * 1024 : 1024), {
    maximumFractionDigits: 1,
  });
  return (
    <div className="grow" id={"backup-" + backup.id}>
      <div className="actions">
        <strong>
          <time dateTime={backup.createdUtc}>{date(backup.createdUtc)}</time>
        </strong>
        <span className={backup.source === "safety" ? "badge green" : "badge"}>
          {sources.get(backup.source) ?? "Backup"}
        </span>
      </div>
      <small>
        {size} {unit} · {count(backup.questions, "question")} · {count(backup.tags, "tag")} ·{" "}
        {intl.formatNumber(Number(backup.activity))} activity{" "}
        {Number(backup.activity) === 1 ? "entry" : "entries"}
      </small>
      {backup.source === "upload" && (
        <small>
          Uploaded <time dateTime={backup.savedUtc}>{date(backup.savedUtc)}</time>
        </small>
      )}
    </div>
  );
}

function saveFile({ name, file }: { name: string; file: Blob }) {
  const link = document.createElement("a");
  link.href = URL.createObjectURL(file);
  link.download = name;
  link.click();
  // Let the browser start the download before releasing the in-memory copy.
  window.setTimeout(() => URL.revokeObjectURL(link.href), 30000);
}

export function BackupSettings() {
  return (
    <section className="panel stack backups" aria-labelledby="backups-title">
      <div>
        <h2 id="backups-title">Database backups</h2>
        <p>
          Save questions, answers, tags, activity, planning data, your choices for Messages and your
          rules for assistants. Activity can include edited or deleted task and event details, and
          email that you sent. Messages and credentials are not part of it.
        </p>
      </div>
      {import.meta.env.DEV ? (
        <p className="notice">
          Open Settings in the installed app to back up or restore your database. This demo uses
          sample data.
        </p>
      ) : (
        <BackupFiles />
      )}
    </section>
  );
}

function BackupFiles() {
  const { api } = useSession();
  const { intl, zone } = useLocale();
  const queries = useQueryClient();
  const picker = useRef<HTMLInputElement>(null);
  const { path, navigate } = useRoute();
  const preference = usePageSize("backups");
  const pageSize = preference.size;
  const results = usePageTarget<HTMLHeadingElement>((next) => navigate(pagePath(next - 1)));
  const [pending, setPending] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const query = useQuery({
    queryKey: ["backups"],
    queryFn: ({ signal }) => api.backups(0, indexLimit, signal),
    gcTime: 0,
  });
  const backups = query.isSuccess ? query.data.items : [];
  const restoring = path.length === 3 && path[1] === "restore";
  const selectedIndex = restoring ? backups.findIndex((backup) => backup.id === path[2]) : -1;
  const selected = backups[selectedIndex];
  const requestedPage =
    path.length === 3 && path[1] === "page" && /^[1-9]\d?$/.test(path[2]) ? Number(path[2]) - 1 : 0;
  const lastPage = Math.max(0, Math.ceil(backups.length / pageSize) - 1);
  const page = selected ? Math.floor(selectedIndex / pageSize) : Math.min(requestedPage, lastPage);
  const visible = backups.slice(page * pageSize, (page + 1) * pageSize);
  const busy = !!pending;
  const route = location.hash;
  function refresh(text: string) {
    if (location.hash === route) {
      navigate(["backups"], true);
      setNotice(text);
    }
    void queries.invalidateQueries({ queryKey: ["backups"] });
  }

  async function perform(action: string, work: () => Promise<void>) {
    if (busy) return;
    setError("");
    setNotice("");
    setPending(action);
    try {
      await work();
    } catch (error) {
      setError(message(error));
    } finally {
      setPending("");
    }
  }

  function create() {
    void perform("Creating backup…", async () => {
      await api.createBackup();
      refresh("Backup created. You can download it from the list below.");
    });
  }
  function upload(file: File) {
    void perform("Checking and saving backup…", async () => {
      if (!/\.daybyday(?: \(\d+\))?\.json$/i.test(file.name) || !file.size)
        return setError("Choose a non-empty .daybyday.json file downloaded from Settings.");
      if (file.size > 32 * 1024 * 1024)
        return setError("Choose a DayByDay backup no larger than 32 MiB.");
      await api.uploadBackup(file);
      refresh("Backup checked and uploaded. Your database is unchanged.");
    });
  }
  function download(backup: Backup) {
    void perform("Preparing download…", async () => {
      saveFile(await api.downloadBackup(backup.id));
      setNotice("Download started. Keep your copy in a private folder.");
    });
  }

  return (
    <>
      <div className="actions backup-controls">
        <button className="primary" onClick={create} disabled={busy}>
          <DatabaseBackup aria-hidden /> Create backup
        </button>
        <input
          hidden
          ref={picker}
          type="file"
          accept=".daybyday.json,.json"
          aria-label="Backup file"
          onChange={(event) => {
            const file = event.currentTarget.files?.[0];
            event.currentTarget.value = "";
            if (file) upload(file);
          }}
        />
        <button
          onClick={() => picker.current?.click()}
          disabled={busy}
          aria-describedby="backup-hint"
        >
          <Upload aria-hidden /> Upload backup
        </button>
      </div>
      <p className="hint" id="backup-hint">
        Upload a trusted <code>.daybyday.json</code> file up to 32 MiB. Only a restore replaces
        data. A file you download is not encrypted, so keep it in a private folder.
      </p>
      <EncryptionNote>
        The backups saved here are encrypted. You can restore them after you change your key.
      </EncryptionNote>
      {error && <p role="alert">{error}</p>}
      {(pending || notice) && <p role="status">{pending || notice}</p>}
      <div>
        <div className="between backup-heading">
          <div>
            <h3 tabIndex={-1} ref={results.target}>
              Saved backups
            </h3>
            <small>Most recently saved first · {zone}</small>
          </div>
          <IconButton
            label="Refresh backups"
            disabled={busy || query.isFetching}
            onClick={() => {
              setError("");
              setNotice("");
              void query.refetch();
            }}
          >
            <RefreshCw aria-hidden />
          </IconButton>
        </div>
        {query.isPending && <p role="status">Loading backups…</p>}
        {query.isError && <p role="alert">{message(query.error)}</p>}
        {query.isSuccess && restoring && !selected && (
          <p role="alert">This backup is no longer available. Choose a saved backup.</p>
        )}
        {query.isSuccess && !query.data.items.length && (
          <p className="empty">
            {page ? "No more backups." : "No backups yet. Create a backup or upload a saved copy."}
          </p>
        )}
        {query.isSuccess && (
          <ul className="backup-list" aria-label="Saved backups">
            {visible.map((backup) => (
              <li key={backup.id} className="row">
                <BackupSummary backup={backup} />
                <div className="actions">
                  <button
                    aria-describedby={"backup-" + backup.id}
                    disabled={busy}
                    onClick={() => download(backup)}
                  >
                    <Download aria-hidden /> Download
                  </button>
                  <button
                    aria-describedby={"backup-" + backup.id}
                    disabled={busy}
                    onClick={() => {
                      setNotice("");
                      setError("");
                      navigate(["backups", "restore", backup.id]);
                    }}
                  >
                    <RotateCcw aria-hidden /> Restore
                  </button>
                </div>
              </li>
            ))}
          </ul>
        )}
        <ListPagination
          label="Backup pages"
          preference={preference}
          page={page + 1}
          count={visible.length}
          total={backups.length}
          change={results.navigate}
          disabled={busy}
        />
      </div>
      {selected && !busy && (
        <RestoreBackup
          key={selected.id}
          backup={selected}
          replacesOldest={query.isSuccess && backups.length >= Number(query.data.limit)}
          close={() => navigate(pagePath(page), true)}
          restored={() => {
            // A write answers with one ID, so the list says what the restore deleted: read it again and compare it
            // with the list from before. A list that cannot be read again names nothing rather than guessing.
            const before = backups;
            void query.refetch().then(({ data }) => {
              const gone = data
                ? before.find((backup) => !data.items.some((item) => item.id === backup.id))
                : undefined;
              refresh(
                "Database restored. Your previous data is saved as a safety copy." +
                  (gone
                    ? ` Your oldest backup, from ${intl.formatDate(gone.createdUtc, { dateStyle: "medium", timeStyle: "short" })}, was deleted to make room.`
                    : ""),
              );
            });
          }}
        />
      )}
    </>
  );
}
