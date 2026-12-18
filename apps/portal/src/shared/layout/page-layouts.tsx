import type { ReactNode, PropsWithChildren } from "react";
import { Bell, Menu, Search } from "lucide-react";
import { IconButton, Language, Lock } from "../ui/controls";
import { useLocale } from "../../providers/preferences";
export function PageHeader({
  title,
  open,
  alert,
}: {
  title: string;
  open: (which: "menu" | "search" | "alerts") => void;
  alert: boolean;
}) {
  const { t } = useLocale();
  return (
    <header className="bar top">
      <div className="actions min-w-0">
        <span className="xl:hidden">
          <IconButton label={t("Menu", "Menu")} onClick={() => open("menu")}>
            <Menu />
          </IconButton>
        </span>
        <div className="min-w-0">
          <span className="crumb">DayByDay /</span>
          <h1 className="truncate">{title}</h1>
        </div>
      </div>
      <div className="actions shrink-0">
        <IconButton
          label={t("Buscar (Ctrl + K)", "Search (Ctrl + K)")}
          onClick={() => open("search")}
        >
          <Search />
        </IconButton>
        <Language />
        <IconButton
          label={t("Notificações", "Notifications")}
          onClick={() => open("alerts")}
        >
          <Bell />
          {alert && <span className="dot" />}
        </IconButton>
        <Lock />
      </div>
    </header>
  );
}
export function ListLayout({
  filters,
  children,
}: PropsWithChildren<{ filters?: ReactNode }>) {
  return (
    <div className="stack">
      {filters && <div className="filters">{filters}</div>}
      {children}
    </div>
  );
}
export function DetailLayout({
  sidebar,
  children,
}: PropsWithChildren<{ sidebar: ReactNode }>) {
  return (
    <div className="detail">
      <div className="stack">{children}</div>
      <aside className="stack">{sidebar}</aside>
    </div>
  );
}
export function SettingsLayout({
  nav,
  children,
}: PropsWithChildren<{ nav: ReactNode }>) {
  return (
    <div className="settings">
      <nav>{nav}</nav>
      <div className="stack">{children}</div>
    </div>
  );
}
