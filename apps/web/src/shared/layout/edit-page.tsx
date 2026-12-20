import { useEffect, useId, useRef, type PropsWithChildren } from "react";
import type { LucideIcon } from "lucide-react";

type Props = PropsWithChildren<{
  title: string;
  icon: LucideIcon;
  close: () => void;
  busy: boolean;
  dirty?: boolean;
}>;

export function EditPage({ title, icon: Icon, close, busy, dirty, children }: Props) {
  const page = useRef<HTMLElement>(null);
  const heading = useId();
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
          {title}
        </h2>
      </header>
      {children}
    </article>
  );
}
