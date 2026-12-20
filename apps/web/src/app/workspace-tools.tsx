import {
  useEffect,
  useId,
  useMemo,
  useRef,
  useState,
  useSyncExternalStore,
  type PropsWithChildren,
  type ReactNode,
} from "react";
import {
  Bell,
  ChevronDown,
  LogOut,
  Moon,
  Search,
  Settings2,
  SlidersHorizontal,
  UserRound,
} from "lucide-react";
import { onHost } from "../shared/constants/app";
import { useSession } from "../providers/session";
import { usePreferences } from "../providers/preferences";
import { IconButton } from "../shared/ui/controls";

export type Tools = {
  settings: (tab: "google" | "mcp" | "backups" | "preferences") => void;
  open: (dialog: "search" | "alerts") => void;
  alert: boolean;
  mobile: boolean;
};

export function useMediaQuery(query: string) {
  const media = useMemo(() => window.matchMedia(query), [query]);
  function subscribe(change: () => void) {
    media.addEventListener("change", change);
    return () => media.removeEventListener("change", change);
  }
  return useSyncExternalStore(subscribe, () => media.matches);
}

export function ShellMenu({
  className,
  label,
  trigger,
  children,
}: PropsWithChildren<{ className: string; label: string; trigger: ReactNode }>) {
  const id = useId();
  const root = useRef<HTMLDivElement>(null);
  const [expanded, setExpanded] = useState(false);
  useEffect(() => {
    if (!expanded) return;
    function outside(event: Event) {
      if (event.target instanceof Node && !root.current?.contains(event.target)) setExpanded(false);
    }
    function escape(event: KeyboardEvent) {
      if (event.key !== "Escape") return;
      event.preventDefault();
      setExpanded(false);
      root.current?.querySelector("button")?.focus();
    }
    document.addEventListener("keydown", escape);
    document.addEventListener("pointerdown", outside);
    document.addEventListener("focusin", outside);
    return () => {
      document.removeEventListener("pointerdown", outside);
      document.removeEventListener("focusin", outside);
      document.removeEventListener("keydown", escape);
    };
  }, [expanded]);
  return (
    <div ref={root} className={"shell-menu " + className}>
      <button
        type="button"
        aria-label={label}
        aria-expanded={expanded}
        aria-controls={expanded ? id : undefined}
        onClick={() => setExpanded(!expanded)}
      >
        {trigger}
      </button>
      {expanded && (
        <div
          className="shell-popover"
          id={id}
          onClick={(event) => {
            if (
              event.target instanceof Element &&
              event.target.closest("button:not([role=switch])")
            )
              setExpanded(false);
          }}
        >
          {children}
        </div>
      )}
    </div>
  );
}

export function UserMenu({ settings }: Pick<Tools, "settings">) {
  const { session, signOut } = useSession();
  const { theme, setTheme } = usePreferences();
  const systemDark = useMediaQuery("(prefers-color-scheme: dark)");
  const dark = theme === "dark" || (theme === "system" && systemDark);
  const email = session.connected ? session.email : null;
  const name = email || (!onHost() ? "Personal workspace" : "Local workspace");
  return (
    <ShellMenu
      className="user-menu"
      label="Open user menu"
      trigger={
        <>
          <span className="owner-avatar">
            {email ? email.slice(0, 2).toUpperCase() : <UserRound />}
          </span>
          <span className="owner-name">
            <strong>Owner</strong>
            <small>{name}</small>
          </span>
          <ChevronDown />
        </>
      }
    >
      <div className="owner-details">
        <strong>Workspace owner</strong>
        <p>{name}</p>
      </div>
      <button onClick={() => settings("google")}>
        <Settings2 /> Google settings
      </button>
      <button onClick={() => settings("preferences")}>
        <SlidersHorizontal /> Preferences
      </button>
      <button
        role="switch"
        aria-checked={dark}
        aria-label="Toggle dark mode"
        onClick={() => setTheme(dark ? "light" : "dark")}
      >
        <Moon /> Dark mode <span className="theme-switch" />
      </button>
      {!import.meta.env.DEV && (
        <button onClick={signOut}>
          <LogOut /> Sign out
        </button>
      )}
    </ShellMenu>
  );
}

export function Notifications({ open, alert }: Pick<Tools, "open" | "alert">) {
  return (
    <IconButton label="Notifications" onClick={() => open("alerts")}>
      <Bell />
      {alert && <span className="alert-dot" aria-label="New notifications" />}
    </IconButton>
  );
}

export function ToolbarActions(props: Tools) {
  return (
    <div className="toolbar-actions">
      {!props.mobile && <Notifications {...props} />}
      <button
        className="command-search"
        onClick={() => props.open("search")}
        aria-keyshortcuts="Control+k Meta+k"
        aria-label="Search workspace"
        title="Search (Ctrl + K)"
      >
        <Search />
        <span>Search workspace</span>
        <kbd>Ctrl K</kbd>
      </button>
      {!props.mobile && <UserMenu settings={props.settings} />}
    </div>
  );
}
