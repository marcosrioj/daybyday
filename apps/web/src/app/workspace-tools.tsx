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
import { useSession } from "../providers/session";
import { usePreferences } from "../providers/preferences";
import { IconButton } from "../shared/ui/controls";

export type Tools = {
  settings: (tab: "integrations" | "preferences") => void;
  open: (dialog: "search" | "alerts") => void;
  unread: number;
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

function UserPopover({ trigger, children }: PropsWithChildren<{ trigger: ReactNode }>) {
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
    <div ref={root} className="user-menu">
      <button
        type="button"
        aria-label="Open user menu"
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
  const email = session.email ?? "";
  const role = session.role === "admin" ? "Admin" : "Your account";
  return (
    <UserPopover
      trigger={
        <>
          <span className="user-avatar">
            {email ? email.slice(0, 2).toUpperCase() : <UserRound />}
          </span>
          <span className="user-name">
            <strong>{role}</strong>
            {email && <small>{email}</small>}
          </span>
          <ChevronDown />
        </>
      }
    >
      <div className="user-details">
        <strong>{role}</strong>
        {email && <p>{email}</p>}
      </div>
      <button onClick={() => settings("integrations")}>
        <Settings2 /> Integrations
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
    </UserPopover>
  );
}

export function Notifications({ open, unread }: Pick<Tools, "open" | "unread">) {
  const count = unread + (unread === 1 ? " unread notification" : " unread notifications");
  return (
    <IconButton
      label="Notifications"
      aria-description={count}
      aria-haspopup="dialog"
      onClick={() => open("alerts")}
    >
      <Bell aria-hidden />
      {unread > 0 && (
        <span className="notification-count" aria-label={count}>
          {unread}
        </span>
      )}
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
        aria-label="Search DayByDay"
        title="Search (Ctrl + K)"
      >
        <Search />
        <span>Search DayByDay</span>
        <kbd>Ctrl K</kbd>
      </button>
      {!props.mobile && <UserMenu settings={props.settings} />}
    </div>
  );
}
