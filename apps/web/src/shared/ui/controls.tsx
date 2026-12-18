import {
  useId,
  useRef,
  useLayoutEffect,
  useState,
  type PropsWithChildren,
  type ButtonHTMLAttributes,
  type ReactNode,
} from "react";
import { createPortal } from "react-dom";
import { Info, X, RefreshCw, Search, CircleAlert, Inbox } from "lucide-react";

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
// Keep help in the active dialog's top layer, outside any clipped table or field.
export function Hint({ label, children }: PropsWithChildren<{ label: string }>) {
  const id = useId();
  const trigger = useRef<HTMLButtonElement>(null);
  const tooltip = useRef<HTMLSpanElement>(null);
  const [host, setHost] = useState<HTMLElement | null>(null);
  function show() {
    setHost(trigger.current?.closest("dialog") ?? document.body);
  }
  useLayoutEffect(() => {
    if (!host) return;
    function place() {
      const button = trigger.current;
      const tip = tooltip.current;
      if (!button || !tip) return;
      const rect = button.getBoundingClientRect();
      const gap = 8;
      const top = rect.top - tip.offsetHeight - gap;
      const left = Math.min(
        window.innerWidth - tip.offsetWidth - 12,
        rect.left + (rect.width - tip.offsetWidth) / 2,
      );
      tip.style.left = Math.max(12, left) + "px";
      tip.style.top =
        Math.max(
          8,
          top > 8 ? top : Math.min(rect.bottom + gap, window.innerHeight - tip.offsetHeight - 8),
        ) + "px";
    }
    function dismiss(event: KeyboardEvent) {
      if (event.key === "Escape") {
        event.preventDefault();
        event.stopPropagation();
        setHost(null);
      }
    }
    function outside(event: PointerEvent) {
      if (!trigger.current?.contains(event.target as Node)) setHost(null);
    }
    place();
    document.addEventListener("keydown", dismiss, true);
    document.addEventListener("pointerdown", outside, true);
    window.addEventListener("resize", place);
    window.addEventListener("scroll", place, true);
    return () => {
      document.removeEventListener("keydown", dismiss, true);
      document.removeEventListener("pointerdown", outside, true);
      window.removeEventListener("resize", place);
      window.removeEventListener("scroll", place, true);
    };
  }, [host]);
  return (
    <>
      <button
        className="context-trigger"
        type="button"
        ref={trigger}
        aria-describedby={host ? id : undefined}
        onFocus={show}
        onBlur={() => setHost(null)}
        onPointerEnter={(event) => {
          if (event.pointerType === "mouse") show();
        }}
        onPointerLeave={(event) => {
          if (event.pointerType === "mouse" && document.activeElement !== event.currentTarget)
            setHost(null);
        }}
        onClick={(event) => {
          event.preventDefault();
          event.stopPropagation();
          show();
        }}
      >
        <Info aria-hidden />
        <span className="sr-only">About {label}</span>
      </button>
      {host &&
        createPortal(
          <span ref={tooltip} role="tooltip" id={id} className="context-popover">
            {children}
          </span>,
          host,
        )}
    </>
  );
}

export function Skeleton({ label = "Loading…" }: { label?: string }) {
  return (
    <div role="status" className="skeleton">
      <span className="sr-only">{label}</span>
      <i />
      <i />
      <i />
    </div>
  );
}

export function EmptyState({ title, children }: PropsWithChildren<{ title: string }>) {
  return (
    <div className="state-card">
      <Inbox aria-hidden />
      <h3>{title}</h3>
      {children}
    </div>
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
      <div role="alert" className="state-card">
        <CircleAlert aria-hidden />
        <h3>Could not refresh.</h3>
        <button onClick={retry}>
          <RefreshCw />
          Retry
        </button>
      </div>
    );
  if (pending) return <Skeleton />;
  return children;
}
const statuses = new Map([
  ["queued", ["Queued", "blue"]],
  ["running", ["Running", "blue"]],
  ["completed", ["Completed", "green"]],
  ["failed", ["Failed", "red"]],
  ["started", ["Started", "blue"]],
  ["succeeded", ["Succeeded", "green"]],
  ["cancelled", ["Cancelled", ""]],
  ["rejected", ["Rejected", ""]],
  ["outcome_unknown", ["Outcome uncertain", "amber"]],
  ["blocked", ["Blocked", "red"]],
]);

export function Status({ status }: { status: string }) {
  const [label, tone] = statuses.get(status) ?? ["Unknown", ""];
  return <span className={"badge " + tone}>{label}</span>;
}
