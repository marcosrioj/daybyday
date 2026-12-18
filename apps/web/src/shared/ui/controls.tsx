import {
  useId,
  useRef,
  useLayoutEffect,
  useState,
  type PropsWithChildren,
  type ButtonHTMLAttributes,
  type ReactNode,
} from "react";
import { X, LockKeyhole, RefreshCw, Search } from "lucide-react";
import { useVault } from "../../providers/vault";
import { zones } from "../constants/app";
export function Mark() {
  return (
    <span className="mark">
      <img src="/day.svg" alt="" width="34" height="34" />
      <span>
        Day<span>By</span>Day
      </span>
    </span>
  );
}
export function IconButton({
  label,
  ...rest
}: ButtonHTMLAttributes<HTMLButtonElement> & { label: string }) {
  return <button type="button" className="icon" title={label} aria-label={label} {...rest} />;
}
export function SearchField({
  label,
  placeholder,
  value,
  onChange,
  focus = false,
}: {
  label: string;
  placeholder: string;
  value: string;
  onChange: (value: string) => void;
  focus?: boolean;
}) {
  return (
    <label className="search-box">
      <Search aria-hidden />
      <span className="sr-only">{label}</span>
      <input
        data-focus={focus || undefined}
        autoComplete="off"
        value={value}
        placeholder={placeholder}
        onChange={(event) => onChange(event.target.value)}
      />
    </label>
  );
}

export function ZonePicker({ zone, onChange }: { zone: string; onChange: (zone: string) => void }) {
  return (
    <label>
      Time zone
      <select value={zone} onChange={(e) => onChange(e.target.value)}>
        {zones.map((z) => (
          <option key={z}>{z}</option>
        ))}
      </select>
    </label>
  );
}
export function Lock() {
  const { lock } = useVault();
  return (
    <IconButton label="Lock" onClick={lock}>
      <LockKeyhole />
    </IconButton>
  );
}
export function Dialog({
  title,
  close,
  children,
}: PropsWithChildren<{ title: string; close: () => void }>) {
  const ref = useRef<HTMLDialogElement>(null);
  const id = useId();
  useLayoutEffect(() => {
    const el = ref.current!;
    const previous = document.activeElement;
    el.showModal();
    el.querySelector<HTMLElement>("[data-focus]")?.focus();
    return () => {
      el.close();
      if (previous instanceof HTMLElement && previous.isConnected)
        previous.focus({ preventScroll: true });
    };
  }, []);
  return (
    <dialog
      ref={ref}
      aria-labelledby={id}
      onCancel={(e) => {
        e.preventDefault();
        close();
      }}
    >
      <div className="bar">
        <h2 id={id}>{title}</h2>
        <div className="actions">
          <Lock />
          <IconButton label="Close" onClick={close}>
            <X />
          </IconButton>
        </div>
      </div>
      {children}
    </dialog>
  );
}
export function ConfirmAction({
  title,
  description,
  commit,
  busy,
}: {
  title: string;
  description: ReactNode;
  commit: () => void;
  busy: boolean;
}) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <button className="primary" type="button" disabled={busy} onClick={() => setOpen(true)}>
        {title}
      </button>
      {open && (
        <Dialog title={title} close={() => setOpen(false)}>
          {description}
          <div className="actions mt-5">
            <button onClick={() => setOpen(false)}>Back</button>
            <button
              className="primary"
              onClick={() => {
                setOpen(false);
                commit();
              }}
            >
              Confirm
            </button>
          </div>
        </Dialog>
      )}
    </>
  );
}
export function ContextHint({ children }: PropsWithChildren) {
  return <p className="hint">{children}</p>;
}
export function State({
  pending,
  error,
  retry,
  children,
}: PropsWithChildren<{
  pending: boolean;
  error: boolean;
  retry: () => unknown;
}>) {
  if (error)
    return (
      <div role="alert" className="row">
        Could not refresh.
        <button onClick={retry}>
          <RefreshCw />
          Retry
        </button>
      </div>
    );
  if (pending)
    return (
      <div className="skeleton" role="status">
        Loading…
      </div>
    );
  return children;
}
const statuses = new Map([
  ["queued", ["Queued", "blue"]],
  ["running", ["Running", "blue"]],
  ["completed", ["Completed", "green"]],
  ["failed", ["Failed", "red"]],
  ["waiting_for_unlock", ["Waiting for unlock", "amber"]],
  ["waiting_for_approval", ["Waiting for approval", "amber"]],
  ["cancelled", ["Cancelled", ""]],
  ["rejected", ["Rejected", ""]],
  ["outcome_unknown", ["Outcome uncertain", "amber"]],
  ["blocked", ["Blocked", "red"]],
]);

export function Status({ status }: { status: string }) {
  const [label, tone] = statuses.get(status) ?? ["Unknown", ""];
  return <span className={"badge " + tone}>{label}</span>;
}
