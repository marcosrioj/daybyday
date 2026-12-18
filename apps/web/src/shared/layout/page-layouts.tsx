import type { PropsWithChildren, ReactNode } from "react";

export function PageHeader({
  title,
  detail,
  children,
}: PropsWithChildren<{ title: string; detail: string }>) {
  return (
    <header className="page-title">
      <div>
        <h1>{title}</h1>
        <p>{detail}</p>
      </div>
      {children && <div className="actions">{children}</div>}
    </header>
  );
}

export function ListLayout({ filters, children }: PropsWithChildren<{ filters?: ReactNode }>) {
  return (
    <div className="stack">
      {filters && <div className="filters">{filters}</div>}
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
    <>
      <nav className="tabs" aria-label="Settings">
        {nav}
      </nav>
      <div className="stack">{children}</div>
    </>
  );
}
