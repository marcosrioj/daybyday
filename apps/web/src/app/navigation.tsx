import { useRef, useState } from "react";
import {
  Activity,
  Bell,
  MessagesSquare,
  CalendarDays,
  History,
  Inbox,
  ListChecks,
  Link2,
  Menu,
  Search,
  Settings2,
  Sun,
  Workflow,
  X,
} from "lucide-react";
import { useSession } from "../providers/session";
import { pages, type Page } from "../shared/constants/app";
import { IconButton, Mark } from "../shared/ui/controls";

export const screens = {
  today: { title: "Today", icon: Sun },
  inbox: {
    title: "Inbox",
    icon: Inbox,
    detail: "Your default Google Tasks list. Quick add creates unscheduled tasks.",
  },
  tasks: {
    title: "Tasks",
    icon: ListChecks,
    detail: "Plan your Google Tasks by list, schedule and deadline.",
  },
  calendar: {
    title: "Calendar",
    icon: CalendarDays,
    detail: "Explore upcoming events and recurring series in Google Calendar.",
  },
  questions: {
    title: "Questions",
    icon: MessagesSquare,
    detail: "Keep answers that help MCP clients make decisions.",
  },
  routines: {
    title: "Routines",
    icon: Workflow,
    detail: "Simulate a routine or schedule it to run locally.",
  },
  runs: {
    title: "Runs",
    icon: History,
    detail: "Review scheduled runs and simulation results.",
  },
  activity: {
    title: "Activity",
    icon: Activity,
    detail: "Review MCP interactions and add details to the log.",
  },
  settings: {
    title: "Settings",
    icon: Settings2,
    detail: "Manage Google, MCP access, backups and display preferences.",
  },
};

export function Navigation({
  page,
  go,
  open,
  alert,
}: {
  page: Page;
  go: (page: Page) => void;
  open: (dialog: "search" | "alerts") => void;
  alert: boolean;
}) {
  const { session } = useSession();
  const [expanded, setExpanded] = useState(false);
  const menu = useRef<HTMLButtonElement>(null);

  return (
    <aside
      className={expanded ? "sidebar open" : "sidebar"}
      onKeyDown={(event) => {
        if (event.key === "Escape" && expanded) {
          setExpanded(false);
          menu.current?.focus();
        }
      }}
    >
      <div className="brand">
        <Mark />
        <div className="mobile-tools">
          <IconButton label="Search (Ctrl + K)" onClick={() => open("search")}>
            <Search />
          </IconButton>
          <IconButton label="Notifications" onClick={() => open("alerts")}>
            <Bell />
            {alert && <span className="alert-dot" />}
          </IconButton>
          <button
            type="button"
            className="icon"
            ref={menu}
            aria-label="Menu"
            aria-expanded={expanded}
            aria-controls="areas"
            onClick={() => setExpanded(!expanded)}
          >
            {expanded ? <X /> : <Menu />}
          </button>
        </div>
      </div>
      <nav id="areas" aria-label="Workspace">
        {pages.map((key) => {
          const { icon: Icon, title } = screens[key];
          return (
            <button
              key={key}
              aria-current={page === key ? "page" : undefined}
              onClick={() => {
                setExpanded(false);
                go(key);
              }}
            >
              <Icon aria-hidden />
              {title}
            </button>
          );
        })}
      </nav>
      <div className="utilities">
        <button onClick={() => open("search")} aria-keyshortcuts="Control+k Meta+k">
          <Search />
          Search <kbd>Ctrl K</kbd>
        </button>
        <button onClick={() => open("alerts")}>
          <Bell />
          Notifications {alert && <span className="alert-dot" aria-label="New notifications" />}
        </button>
      </div>
      <footer>
        {session.connected ? (
          <span>
            <span className="dot" />
            Google connected
          </span>
        ) : (
          <button onClick={() => go("settings")}>
            <Link2 />
            Google settings
          </button>
        )}
      </footer>
    </aside>
  );
}
