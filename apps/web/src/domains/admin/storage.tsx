import { useQuery } from "@tanstack/react-query";
import { Eraser, PackageOpen } from "lucide-react";
import { useSession, useWrite } from "../../providers/session";
import { ContextHint, State } from "../../shared/ui/controls";

const titles = new Map([
  ["attachments", "Attachments"],
  ["backups", "Backups"],
]);

function size(bytes: number) {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

// Where attachments and backups live. The store speaks the S3 API, so the same page serves MinIO, Amazon S3 and any other
// store that does. The keys stay with the host and are never shown.
export function Storage() {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const storage = useQuery({ queryKey: ["admin", "storage"], queryFn: api.adminStorage });
  const data = storage.data;
  return (
    <section className="panel stack" aria-label="Storage">
      <div>
        <h2>Storage</h2>
        <p>
          Attachments and backups are kept in an S3-compatible object store, not in files on the app
          server. It runs beside the app in Docker and can later move to Amazon S3 or Azure.
        </p>
      </div>
      <State pending={storage.isPending} error={storage.isError} retry={storage.refetch}>
        {data && (
          <>
            <p role="status">
              {data.provider === "none"
                ? "No store is configured, so attachments and backups are unavailable."
                : data.reachable
                  ? `Connected to ${data.location}, bucket ${data.bucket}.`
                  : `The store at ${data.location} is not answering. Attachments and backups are unavailable until it does.`}
            </p>
            <ul className="stack">
              {data.areas.map((raw) => {
                const area = {
                  ...raw,
                  objects: Number(raw.objects),
                  bytes: Number(raw.bytes),
                  pending: Number(raw.pending),
                  pendingBytes: Number(raw.pendingBytes),
                  unreferenced: Number(raw.unreferenced),
                };
                return (
                  <li key={area.name} className="between">
                    <div>
                      <h3>{titles.get(area.name) ?? area.name}</h3>
                      <small>
                        {area.objects} files, {size(area.bytes)} stored.
                        {area.pending > 0 &&
                          ` ${area.pending} still outside the store (${size(area.pendingBytes)}).`}
                        {area.unreferenced > 0 && ` ${area.unreferenced} that nothing uses.`}
                      </small>
                    </div>
                    <div className="actions">
                      <button
                        disabled={busy || area.pending === 0 || !data.reachable}
                        onClick={() => void write(() => api.moveStorage(area.name))}
                      >
                        <PackageOpen />
                        Move into the store
                      </button>
                      <button
                        disabled={busy || area.unreferenced === 0 || !data.reachable}
                        onClick={() => void write(() => api.sweepStorage(area.name))}
                      >
                        <Eraser />
                        Remove unused files
                      </button>
                    </div>
                  </li>
                );
              })}
            </ul>
          </>
        )}
      </State>
      <ContextHint>
        Moving checks every file by reading it back before the old copy goes. Unused files are what
        a write that failed half way leaves behind. The store address, bucket and keys are host
        settings.
      </ContextHint>
      {error && <p role="alert">{error}</p>}
    </section>
  );
}
