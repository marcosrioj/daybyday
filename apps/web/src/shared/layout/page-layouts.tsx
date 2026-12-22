import { useEffect, useRef, type PropsWithChildren, type ReactNode } from "react";
import { ChevronRight } from "lucide-react";
import { Hint } from "../ui/controls";

export function PageHeader({
  title,
  group,
  trail,
  detail,
  children,
}: PropsWithChildren<{ title: string; group: string; detail: string; trail?: ReactNode }>) {
  return (
    <header className="page-toolbar">
      <div className="toolbar-inner">
        <nav aria-label="Breadcrumb">
          {trail ?? (
            <>
              <span title={group}>{group}</span>
              <ChevronRight aria-hidden />
            </>
          )}
          <h1 title={title} aria-current="page">
            {title}
          </h1>
          <Hint label="Page">{detail}</Hint>
        </nav>
        {children}
      </div>
    </header>
  );
}

export function ListLayout({ filters, children }: PropsWithChildren<{ filters?: ReactNode }>) {
  return (
    <div className="stack list-layout">
      {filters && (
        <section className="panel list-refine">
          <h2>Refine view</h2>
          {filters}
        </section>
      )}
      {children}
    </div>
  );
}

export function DetailLayout({ sidebar, children }: PropsWithChildren<{ sidebar: ReactNode }>) {
  return (
    <div className="detail">
      <div className="stack">{children}</div>
      <aside className="stack">{sidebar}</aside>
    </div>
  );
}

// Below the wide layout the sections form a strip that scrolls sideways. Keep the open section
// in view and fade the edge that hides more sections.
export function SettingsLayout({
  nav,
  label = "Settings",
  children,
}: PropsWithChildren<{ nav: ReactNode; label?: string }>) {
  const strip = useRef<HTMLElement>(null);
  const shown = useRef<string | null>(null);
  useEffect(() => {
    const area = strip.current;
    if (!area) return;
    const edges = () => {
      area.dataset.start = String(area.scrollLeft > 1);
      area.dataset.end = String(area.scrollLeft + area.clientWidth < area.scrollWidth - 1);
    };
    const active = area.querySelector<HTMLElement>("[aria-current]");
    if (active && active.textContent !== shown.current && area.scrollWidth > area.clientWidth) {
      const at = active.getBoundingClientRect();
      const box = area.getBoundingClientRect();
      area.scrollLeft += at.left - box.left - (box.width - at.width) / 2;
    }
    shown.current = active?.textContent ?? null;
    edges();
    area.addEventListener("scroll", edges, { passive: true });
    window.addEventListener("resize", edges);
    return () => {
      area.removeEventListener("scroll", edges);
      window.removeEventListener("resize", edges);
    };
  });
  return (
    <div className="settings-layout">
      <nav className="panel settings-nav" aria-label={label} ref={strip}>
        {nav}
      </nav>
      <div className="stack">{children}</div>
    </div>
  );
}
