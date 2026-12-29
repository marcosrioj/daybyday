import { useRef, useState, type FormEvent } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Download,
  History as HistoryIcon,
  ListTodo,
  Paperclip,
  Plus,
  RotateCcw,
  Trash2,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { message } from "../../platform/api";
import type { Entry, Schema } from "../../shared/types/contracts";
import { IconButton } from "../../shared/ui/controls";
import { SectionTitle } from "../../shared/ui/section-title";

const syncLabels: Record<string, readonly [string, string]> = {
  synced: ["Synced", "green"],
  pending_push: ["Waiting to be sent", "amber"],
  pending_pull: ["Update waiting", "amber"],
  conflict: ["Sync conflict", "red"],
  local_only: ["Only in DayByDay", ""],
};

// Where a record stands against the connected account. Without one every record is local only, which is a complete state.
export function SyncBadge({ state }: { state: string }) {
  const [text, tone] = syncLabels[state] ?? [state, ""];
  return (
    <span className={("badge " + tone).trim()} data-sync-state={state}>
      {text}
    </span>
  );
}

export function priorityName(priority: number) {
  return ["None", "Low", "Medium", "High"][priority] ?? "None";
}

// Items inside a task. A checked item keeps its state when a batch of items is imported again.
export function Checklist({ taskId, total }: { taskId: string; total: number }) {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const checks = useWrite();
  const waiting = useRef(new Map<string, boolean>());
  const queries = useQueryClient();
  const [text, setText] = useState("");
  const queryKey = ["task-items", taskId];
  const query = useQuery({
    queryKey,
    queryFn: ({ signal }) => api.checklist(taskId, signal),
    staleTime: 10_000,
  });
  const list = query.data;
  const items = list?.items ?? [];
  // Show a check at once. Send one after another, because each of them changes the version of the task.
  function check(id: string, checked: boolean) {
    void queries.cancelQueries({ queryKey });
    queries.setQueryData<typeof list>(
      queryKey,
      (list) =>
        list && {
          ...list,
          items: list.items.map((item) => (item.id === id ? { ...item, checked } : item)),
        },
    );
    waiting.current.set(id, checked);
    void checks.write(
      async () => {
        try {
          // An item that is checked again meanwhile goes to the end of the map and is sent again.
          for (const [itemId, on] of waiting.current) {
            waiting.current.delete(itemId);
            await api.updateChecklistItem(taskId, itemId, { checked: on });
          }
        } finally {
          waiting.current.clear();
        }
      },
      undefined,
      false,
    );
  }
  function add(event: FormEvent) {
    event.preventDefault();
    const value = text.trim();
    if (!value || !list) return;
    void write(
      () => api.addChecklistItem(taskId, value, list.etag),
      () => setText(""),
      false,
    );
  }
  return (
    <section className="stack" aria-labelledby={"items-" + taskId}>
      <SectionTitle
        icon={ListTodo}
        tone="green"
        title="Checklist"
        id={"items-" + taskId}
        count={
          items.length
            ? items.filter((item) => item.checked).length + " of " + items.length
            : !list && total
        }
      />
      {query.isError && <p role="alert">{message(query.error)}</p>}
      {!!items.length && (
        <ul className="record-children">
          {items.map((item) => (
            <li key={item.id}>
              <label className="check">
                <input
                  type="checkbox"
                  checked={item.checked}
                  disabled={busy}
                  onChange={(event) => check(item.id, event.target.checked)}
                />
                <span style={item.checked ? { textDecoration: "line-through" } : undefined}>
                  {item.text}
                </span>
              </label>
              <IconButton
                label={"Remove item · " + item.text}
                disabled={busy || checks.busy}
                onClick={() =>
                  void write(() => api.deleteChecklistItem(taskId, item.id), undefined, false)
                }
              >
                <Trash2 />
              </IconButton>
            </li>
          ))}
        </ul>
      )}
      <form className="actions" onSubmit={add}>
        <input
          aria-label="New checklist item"
          value={text}
          maxLength={500}
          placeholder="Add an item"
          onChange={(event) => setText(event.target.value)}
        />
        <button disabled={busy || checks.busy || !text.trim() || !list}>
          <Plus aria-hidden /> Add item
        </button>
      </form>
      {(error || checks.error) && <p role="alert">{error || checks.error}</p>}
    </section>
  );
}

function size(bytes: number) {
  return bytes < 1024
    ? bytes + " B"
    : bytes < 1024 * 1024
      ? (bytes / 1024).toFixed(1) + " KB"
      : (bytes / 1024 / 1024).toFixed(1) + " MB";
}

// Files stay in the storage of DayByDay and travel with Settings backups. A file may hold up to 10 MB.
export function Attachments({ item }: { item: Entry }) {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const { stamp } = useLocale();
  const input = useRef<HTMLInputElement>(null);
  const [problem, setProblem] = useState("");
  const query = useQuery({
    queryKey: ["attachments", item.kind, item.id],
    queryFn: ({ signal }) => api.attachments(item.kind, item.id, signal),
    staleTime: 10_000,
    enabled: !!item.id,
  });
  async function upload(file: File) {
    setProblem("");
    if (file.size > 10 * 1024 * 1024) {
      setProblem("Choose a file of up to 10 MB.");
      return;
    }
    const buffer = new Uint8Array(await file.arrayBuffer());
    let binary = "";
    for (let i = 0; i < buffer.length; i += 0x8000) {
      binary += String.fromCharCode(...buffer.subarray(i, i + 0x8000));
    }
    await write(
      () =>
        api.addAttachment(item.kind, item.id, {
          fileName: file.name,
          contentType: file.type || null,
          contentBase64: btoa(binary),
        }),
      undefined,
      false,
    );
    if (input.current) input.current.value = "";
  }
  async function download(row: Schema["AttachmentDto"]) {
    try {
      const { contentBase64 } = await api.attachment(row.id);
      const bytes = Uint8Array.from(atob(contentBase64), (c) => c.charCodeAt(0));
      const url = URL.createObjectURL(new Blob([bytes], { type: row.contentType }));
      const link = document.createElement("a");
      link.href = url;
      link.download = row.fileName;
      link.click();
      URL.revokeObjectURL(url);
    } catch (failure) {
      setProblem(message(failure));
    }
  }
  const rows = query.data ?? [];
  return (
    <section className="stack" aria-labelledby={"files-" + item.id}>
      <SectionTitle
        icon={Paperclip}
        tone="amber"
        title="Attachments"
        id={"files-" + item.id}
        count={rows.length}
      />
      {!!rows.length && (
        <ul className="record-children">
          {rows.map((row) => (
            <li key={row.id}>
              <span>
                <strong>{row.fileName}</strong> · {size(Number(row.sizeBytes))} ·{" "}
                {stamp(row.createdUtc)}
              </span>
              <span className="actions">
                <IconButton label={"Download · " + row.fileName} onClick={() => void download(row)}>
                  <Download />
                </IconButton>
                <IconButton
                  label={"Remove attachment · " + row.fileName}
                  disabled={busy}
                  onClick={() => void write(() => api.deleteAttachment(row.id), undefined, false)}
                >
                  <Trash2 />
                </IconButton>
              </span>
            </li>
          ))}
        </ul>
      )}
      <div className="actions">
        <input
          ref={input}
          type="file"
          aria-label="Attach a file"
          disabled={busy}
          onChange={(event) => {
            const file = event.target.files?.[0];
            if (file) void upload(file);
          }}
        />
      </div>
      {(problem || error) && <p role="alert">{problem || error}</p>}
    </section>
  );
}

// The last changes to one record. Undo reverses the latest operation as a whole, and fails when the record changed since.
export function History({ item }: { item: Entry }) {
  const { api } = useSession();
  const { write, busy, error } = useWrite();
  const { stamp } = useLocale();
  const query = useQuery({
    queryKey: ["history", item.kind, item.id],
    queryFn: ({ signal }) => api.history(item.kind, item.id, signal),
    staleTime: 10_000,
    enabled: !!item.id,
  });
  const versions = query.data?.versions ?? [];
  const latest = versions.find((step) => !step.undone);
  if (!versions.length) return null;
  const labels: Record<string, string> = {
    create: "Created",
    update: "Edited",
    delete: "Deleted",
    undo: "Undid a change",
    complete: "Completed",
    reopen: "Reopened",
  };
  return (
    <section className="stack" aria-labelledby={"history-" + item.id}>
      <SectionTitle icon={HistoryIcon} tone="violet" title="History" id={"history-" + item.id} />
      <ul className="record-children">
        {versions.slice(0, 8).map((step) => (
          <li key={step.id}>
            <span>
              {labels[step.operation] ?? step.operation}
              {step.fields.length ? " · " + step.fields.join(", ") : ""} · {stamp(step.createdUtc)}
              {step.undone ? " · undone" : ""}
            </span>
          </li>
        ))}
      </ul>
      {latest && latest.operation !== "create" && Number(latest.records) > 1 && (
        <p className="hint">
          The last change was made to {latest.records} records together. Undoing it takes all of
          them back.
        </p>
      )}
      {latest && latest.operation !== "create" && (
        <div className="actions">
          <button
            disabled={busy}
            onClick={() => void write(() => api.undoChange(item.kind, latest.operationId))}
          >
            <RotateCcw aria-hidden /> Undo last change
          </button>
        </div>
      )}
      {error && <p role="alert">{error}</p>}
    </section>
  );
}
