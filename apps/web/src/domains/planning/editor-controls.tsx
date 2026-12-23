import { ExternalLink, Save, Trash2 } from "lucide-react";
import type { ReactNode } from "react";
import { createPortal } from "react-dom";
import { useLocale } from "../../providers/preferences";
import { webHostName } from "../../platform/providers";
import type { Entry } from "../../shared/types/contracts";
import { ActionIcon } from "../../shared/ui/action-icon";
import { Dialog } from "../../shared/ui/controls";
import { ActionBar } from "../../shared/ui/form-fields";
import { recordRoute } from "./record-route";
import { useRoute } from "../../shared/lib/route";

export function useDeleteRoute(id: string) {
  const { page, path, navigate, returnTo } = useRoute();
  const record = recordRoute(page, path);
  const deleting =
    path.at(-1) === "delete" &&
    (record
      ? record.ref.id === id && record.tail[0] === "edit"
      : path.at(-4) === "edit" && path.at(-2) === id);
  function setDeleting(next: boolean) {
    if (next && !deleting) navigate([...path, "delete"]);
    else if (!next && deleting) returnTo(path.slice(0, -1), true);
  }
  return [deleting, setDeleting] as const;
}

export function EditorMode({
  detailed,
  change,
}: {
  detailed: boolean;
  change: (value: boolean) => void;
}) {
  return (
    <div className="editor-mode" role="group" aria-label="Editor fields">
      <button
        type="button"
        aria-pressed={!detailed}
        onClick={(event) => {
          // Keep invalid advanced inputs reachable instead of hiding them on a mode change.
          const invalid = event.currentTarget.form?.querySelector<HTMLInputElement>(
            ".editor-details input:invalid",
          );
          if (invalid) invalid.reportValidity();
          else change(false);
        }}
      >
        Simple
      </button>
      <button type="button" aria-pressed={detailed} onClick={() => change(true)}>
        Detailed
      </button>
    </div>
  );
}

export function ProviderLink({
  href,
  children,
  resource = false,
}: {
  href?: string | null;
  children?: ReactNode;
  resource?: boolean;
}) {
  if (!href || !URL.canParse(href)) return null;
  const url = new URL(href);
  if (url.protocol !== "https:" || url.username || url.password || url.port) return null;
  const name = webHostName(url);
  if (!resource && !name) return null;
  return (
    <a className="provider-link" href={url.href} target="_blank" rel="noopener noreferrer">
      <span>
        {children ?? `Open in ${name}`}
        {resource && " · " + url.hostname}
      </span>{" "}
      <ExternalLink aria-hidden />
    </a>
  );
}

export function GuestNote() {
  return <p>DayByDay does not email guests, but a connected calendar may tell them.</p>;
}

type DeleteProps = {
  item: Entry;
  confirm: () => void;
  close: () => void;
  busy: boolean;
  error: string;
  hasChildren?: boolean;
  disabled?: boolean;
};

export function DeleteConfirmation({
  item,
  confirm,
  close,
  busy,
  error,
  hasChildren,
  disabled,
}: DeleteProps) {
  const { zone, stamp } = useLocale();
  const event = item.kind === "event";
  const recurring = event && item.recurring;
  const subject = recurring ? "this occurrence" : item.kind;
  const unavailable = disabled || item.readOnly || !item.etag;
  const cancel = () => {
    if (!busy) close();
  };
  // Keep the dialog outside list rows and the editor's form. Enter on the
  // initially focused Cancel control must never submit an edit or a deletion.
  return createPortal(
    <Dialog title={"Delete " + subject} close={cancel}>
      <div className="stack delete-review">
        <div>
          <strong>{item.title || "Untitled " + item.kind}</strong>
          <p>
            {!event && item.listName}
            {!event && item.listName && item.dueDate && " · "}
            {event && item.startUtc ? (
              <time dateTime={item.startUtc}>
                {stamp(item.startUtc)} · {zone}
              </time>
            ) : (
              item.dueDate && (
                <time dateTime={item.dueDate}>
                  {item.dueDate}
                  {event && " · All day"}
                </time>
              )
            )}
          </p>
        </div>
        <p role="alert">
          {recurring
            ? "Delete only this occurrence?"
            : event
              ? "Delete this event?"
              : hasChildren === false
                ? "Delete this task?"
                : "Delete this task and any subtasks?"}
        </p>
        {recurring && <p>All other dates in this series will stay on your calendar.</p>}
        {event && Number(item.attendeeCount) > 0 && <GuestNote />}
        {error ? (
          <p role="alert">{error}</p>
        ) : (
          unavailable && (
            <p role="alert">
              This item changed or is unavailable. Review it again before deleting.
            </p>
          )
        )}
        <div className="actions">
          <button type="button" data-focus onClick={cancel} disabled={busy}>
            Cancel
          </button>
          <button type="button" className="danger" disabled={busy || unavailable} onClick={confirm}>
            {busy ? "Deleting…" : "Confirm deletion"}
          </button>
        </div>
      </div>
    </Dialog>,
    document.body,
  );
}

type ActionsProps = {
  item: Entry;
  busy: boolean;
  error: string;
  saveLabel: string;
  disabled?: boolean;
  deleting: boolean;
  setDeleting: (value: boolean) => void;
  remove?: () => void;
  close: () => void;
  children?: ReactNode;
};

export function EditorActions({
  item,
  busy,
  error,
  saveLabel,
  disabled,
  deleting,
  setDeleting,
  remove,
  close,
  children,
}: ActionsProps) {
  const subject = item.kind === "event" && item.recurring ? "this occurrence" : "this " + item.kind;
  return (
    <footer className="editor-actions">
      {error && !deleting && <p role="alert">{error}</p>}
      <ActionBar>
        <button type="submit" className="primary" disabled={busy || disabled}>
          <Save aria-hidden /> {busy ? "Saving…" : saveLabel}
        </button>
        {item.etag && (
          <button type="button" onClick={close} disabled={busy}>
            Cancel
          </button>
        )}
        {children}
        {remove && (
          <ActionIcon
            label="Delete"
            hint={"Delete " + subject + " after confirmation"}
            tone="danger"
            aria-haspopup="dialog"
            disabled={busy}
            onClick={() => setDeleting(true)}
          >
            <Trash2 aria-hidden />
          </ActionIcon>
        )}
      </ActionBar>
      {deleting && remove && (
        <DeleteConfirmation
          item={item}
          confirm={remove}
          close={() => setDeleting(false)}
          busy={busy}
          error={error}
        />
      )}
    </footer>
  );
}
