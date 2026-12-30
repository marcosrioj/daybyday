import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Archive, Database, Eraser, Files, Folder, Mail, Paperclip } from "lucide-react";
import { useWrite } from "../../providers/session";
import { fileSize } from "../../shared/lib/files";
import type { Schema } from "../../shared/types/contracts";
import { Dialog, EmptyState, State } from "../../shared/ui/controls";
import { SectionTitle } from "../../shared/ui/section-title";

const areas = new Map([
  ["attachments", { name: "Attachments", icon: Paperclip }],
  ["backups", { name: "Backups", icon: Archive }],
  ["messages", { name: "Pending email", icon: Mail }],
]);

// An unavailable store can report zero for every area. Its actual usage is unknown.
export function storageTotals(storage: Schema["StorageDto"]) {
  const bytes = storage.areas.reduce((sum, item) => sum + Number(item.bytes), 0);
  const files = storage.areas.reduce((sum, item) => sum + Number(item.objects), 0);
  const unused = storage.areas.reduce((sum, item) => sum + Number(item.unreferenced), 0);
  const online = storage.configured && storage.reachable;
  return { online, files, unused, bytes, size: online ? fileSize(bytes) : "—" };
}

export function Storage() {
  const { api, write, busy, error } = useWrite();
  const [cleaning, setCleaning] = useState<string>();
  const storage = useQuery({ queryKey: ["admin", "storage"], queryFn: api.adminStorage });
  const data = storage.data;
  if (!data)
    return <State pending={storage.isPending} error={storage.isError} retry={storage.refetch} />;
  const { online, bytes, files, unused, size } = storageTotals(data);
  const target = data.areas.find((area) => area.name === cleaning);
  const close = () => setCleaning(undefined);
  return (
    <State pending={storage.isPending} error={storage.isError} retry={storage.refetch}>
      <section className="panel stack">
        <SectionTitle title="Object store" icon={Database} tone="cyan">
          <span className={online ? "badge green" : "badge amber"}>
            {online ? "Connected" : data.configured ? "Unavailable" : "Not configured"}
          </span>
        </SectionTitle>
        <p role="status">
          {!data.configured
            ? "No store is configured. Attachments and backups are unavailable."
            : online
              ? `Connected to ${data.location}, bucket ${data.bucket}.`
              : `The store at ${data.location} is not answering. Attachments and backups are unavailable until it does.`}
        </p>
        <dl className="data storage-totals">
          <div>
            <dt>Space used</dt>
            <dd>{size}</dd>
          </div>
          <div>
            <dt>Total files</dt>
            <dd>{online ? files : "—"}</dd>
          </div>
          <div>
            <dt>Unused files</dt>
            <dd>{online ? unused : "—"}</dd>
          </div>
        </dl>
      </section>
      <section className="panel stack">
        <SectionTitle title="Usage by area" icon={Files} />
        {data.areas.length ? (
          <ul className="admin-rows">
            {data.areas.map((area) => {
              const { name, icon: Icon } = areas.get(area.name) ?? {
                name: area.name,
                icon: Folder,
              };
              const count = Number(area.objects);
              const unreferenced = Number(area.unreferenced);
              return (
                <li key={area.name} className="storage-area">
                  <div>
                    <div className="between">
                      <strong>
                        <Icon aria-hidden />
                        {name}
                      </strong>
                      <strong>{online ? fileSize(Number(area.bytes)) : "—"}</strong>
                    </div>
                    {online && bytes > 0 && (
                      <progress
                        className="day-progress"
                        aria-label={name + " share of stored bytes"}
                        value={Number(area.bytes)}
                        max={bytes}
                      />
                    )}
                    <small>
                      {online
                        ? `${count} ${count === 1 ? "file" : "files"} · ${unreferenced} unused`
                        : "Usage unavailable"}
                    </small>
                  </div>
                  <button
                    className={online && unreferenced ? "danger" : ""}
                    disabled={busy || !online || !unreferenced}
                    onClick={() => setCleaning(area.name)}
                  >
                    <Eraser aria-hidden /> Remove unused files
                  </button>
                </li>
              );
            })}
          </ul>
        ) : (
          <EmptyState title="No storage areas to display" />
        )}
        <p className="hint">
          An interrupted save can leave files that no record uses. Cleanup affects only unused files
          in the area you choose.
        </p>
        {error && <p role="alert">{error}</p>}
      </section>
      {target && (
        <Dialog title="Remove unused files?" close={close}>
          <div className="stack">
            <p>
              Remove all unused files in{" "}
              <strong>{areas.get(target.name)?.name ?? target.name}</strong> across all accounts?
              The last check found {target.unreferenced}. This cannot be undone.
            </p>
            <div className="actions">
              <button data-focus onClick={close}>
                Cancel
              </button>
              <button
                className="danger"
                disabled={busy || !online || !Number(target.unreferenced)}
                onClick={() => {
                  close();
                  void write(() => api.sweepStorage(target.name));
                }}
              >
                Remove unused files
              </button>
            </div>
          </div>
        </Dialog>
      )}
    </State>
  );
}
