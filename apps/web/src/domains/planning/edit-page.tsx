import { useEffect, useId, useRef, type PropsWithChildren } from "react";
import { CalendarDays, ListChecks } from "lucide-react";
import type { Entry } from "../../shared/types/contracts";
import { Dialog } from "../../shared/ui/controls";

type Props = PropsWithChildren<{ item: Entry; close: () => void; busy: boolean; dirty?: boolean }>;

// Creation is a quick capture. Existing records have an addressable workspace page.
export function EditorFrame({ item, close, busy, dirty, children }: Props) {
  if (!item.etag) {
    return (
      <Dialog title={item.kind === "task" ? "Google task" : "Google Calendar event"} close={close}>
        {children}
      </Dialog>
    );
  }
  return (
    <EditPage item={item} close={close} busy={busy} dirty={dirty}>
      {children}
    </EditPage>
  );
}

function EditPage({ item, close, busy, dirty, children }: Props) {
  const page = useRef<HTMLElement>(null);
  const heading = useId();
  const Icon = item.kind === "task" ? ListChecks : CalendarDays;
  useEffect(() => {
    if (document.querySelector("dialog[open]")) return;
    // A phone should not lose the top of the page to its software keyboard.
    const target = page.current?.querySelector<HTMLElement>(
      window.matchMedia("(pointer: coarse)").matches ? "h2" : "[data-focus]",
    );
    target?.focus({ preventScroll: true });
  }, []);
  useEffect(() => {
    if (!dirty) return;
    const preventLoss = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", preventLoss);
    return () => window.removeEventListener("beforeunload", preventLoss);
  }, [dirty]);
  useEffect(() => {
    function escape(event: KeyboardEvent) {
      if (
        event.key !== "Escape" ||
        event.defaultPrevented ||
        event.isComposing ||
        busy ||
        document.querySelector("dialog[open]")
      )
        return;
      event.preventDefault();
      close();
    }
    window.addEventListener("keydown", escape);
    return () => window.removeEventListener("keydown", escape);
  }, [close, busy]);
  return (
    <article
      ref={page}
      data-unsaved={dirty || undefined}
      className="panel stack edit-page"
      aria-labelledby={heading}
    >
      <header className="record-heading">
        <span className="icon-block">
          <Icon aria-hidden />
        </span>
        <h2 tabIndex={-1} id={heading}>
          {item.title || "Untitled " + item.kind}
        </h2>
      </header>
      {children}
    </article>
  );
}
