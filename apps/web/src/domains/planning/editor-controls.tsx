import { ExternalLink, Save, Trash2 } from "lucide-react";
import { useLayoutEffect, useRef, type ReactNode } from "react";
import { ActionBar } from "../../shared/ui/form-fields";
import { recordRoute } from "./record-route";
import { useRoute } from "../../shared/lib/route";

export function useDeleteRoute(id: string) {
  const { page, path, navigate } = useRoute();
  const record = recordRoute(page, path);
  const deleting =
    path.at(-1) === "delete" &&
    (record
      ? record.ref.id === id && record.tail[0] === "edit"
      : path.at(-4) === "edit" && path.at(-2) === id);
  function setDeleting(next: boolean) {
    if (next && !deleting) navigate([...path, "delete"], !!record);
    else if (!next && deleting) navigate(path.slice(0, -1), true);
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
  children: ReactNode;
  resource?: boolean;
}) {
  if (!href || !URL.canParse(href)) return null;
  const url = new URL(href);
  if (url.protocol !== "https:" || url.username || url.password || url.port) return null;
  if (!resource && !url.hostname.endsWith(".google.com") && url.hostname !== "google.com")
    return null;
  return (
    <a className="provider-link" href={url.href} target="_blank" rel="noopener noreferrer">
      <span>
        {children}
        {resource && " · " + url.hostname}
      </span>{" "}
      <ExternalLink aria-hidden />
    </a>
  );
}

type ActionsProps = {
  busy: boolean;
  error: string;
  saveLabel: string;
  disabled?: boolean;
  confirm: string;
  deleting: boolean;
  setDeleting: (value: boolean) => void;
  remove?: () => void;
  children?: ReactNode;
};

export function EditorActions({
  busy,
  error,
  saveLabel,
  disabled,
  confirm,
  deleting,
  setDeleting,
  remove,
  children,
}: ActionsProps) {
  const cancel = useRef<HTMLButtonElement>(null);
  useLayoutEffect(() => {
    if (deleting) cancel.current?.focus();
  }, [deleting]);
  return (
    <footer className="editor-actions">
      {error && <p role="alert">{error}</p>}
      {deleting ? (
        <>
          <p role="alert">{confirm}</p>
          <ActionBar>
            <button
              type="button"
              ref={cancel}
              data-focus
              onClick={() => setDeleting(false)}
              disabled={busy}
            >
              Cancel
            </button>
            <button type="button" className="danger" disabled={busy} onClick={remove}>
              {busy ? "Deleting…" : "Confirm deletion"}
            </button>
          </ActionBar>
        </>
      ) : (
        <ActionBar>
          <button type="submit" className="primary" disabled={busy || disabled}>
            <Save aria-hidden /> {busy ? "Saving…" : saveLabel}
          </button>
          {children}
          {remove && (
            <button
              type="button"
              className="danger"
              disabled={busy}
              onClick={() => setDeleting(true)}
            >
              <Trash2 aria-hidden /> Delete
            </button>
          )}
        </ActionBar>
      )}
    </footer>
  );
}
