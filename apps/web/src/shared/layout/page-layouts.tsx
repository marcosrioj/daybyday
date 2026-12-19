import type { PropsWithChildren, ReactNode } from "react";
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

export function SettingsLayout({ nav, children }: PropsWithChildren<{ nav: ReactNode }>) {
  return (
    <div className="settings-layout">
      <nav className="panel settings-nav" aria-label="Settings">
        {nav}
      </nav>
      <div className="stack">{children}</div>
    </div>
  );
}
