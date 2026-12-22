import { useLayoutEffect, useRef, useState } from "react";
import {
  Activity,
  CalendarDays,
  Menu,
  MessagesSquare,
  PanelLeftClose,
  PanelLeftOpen,
  ServerCog,
  Settings2,
  Sun,
  X,
} from "lucide-react";
import { useSession } from "../providers/session";
import { pages, type Page } from "../shared/constants/app";
import { IconButton, Mark } from "../shared/ui/controls";
import { UserMenu, Notifications, type Tools } from "./workspace-tools";

export const screens = {
  today: {
    title: "Today",
    icon: Sun,
    group: "Modules",
    detail: "Your tasks and events for today.",
  },
  calendar: {
    title: "Calendar",
    icon: CalendarDays,
    group: "Modules",
    detail: "Plan events and tasks by day, week or list.",
  },
  questions: {
    title: "Questions",
    icon: MessagesSquare,
    group: "Modules",
    detail: "Keep answers and tags that help MCP clients make decisions.",
  },
  activity: {
    title: "Activity",
    icon: Activity,
    group: "Administration",
    detail: "Review changes, inspect interactions and add details to the log.",
  },
  admin: {
    title: "Admin",
    icon: ServerCog,
    group: "Administration",
    detail: "Run this installation: variables, people and where files are stored.",
  },
  settings: {
    title: "Settings",
    icon: Settings2,
    group: "Account",
    detail: "Manage Google, Mail, OpenAI, MCP access, backups and display preferences.",
  },
};
// Admin belongs to the owner. A member never sees it, and the server refuses it anyway.
export const ownerPages: readonly Page[] = ["admin"];
export const visiblePages = (member: boolean) =>
  pages.filter((page) => !member || !ownerPages.includes(page));

type Props = Tools & {
  page: Page;
  go: (page: Page) => void;
  compact: boolean;
  toggle: () => void;
};

function Home({ go }: Pick<Props, "go">) {
  return (
    <button className="brand" aria-label="DayByDay home" onClick={() => go("today")}>
      <Mark />
    </button>
  );
}

function Sidebar({ page, compact, go, toggle, settings, close }: Props & { close?: () => void }) {
  const { session } = useSession();
  const toggleLabel = compact ? "Expand sidebar" : "Collapse sidebar";
  const google = session.connected ? "Google connected" : "Google settings";
  const shown = visiblePages(session.role === "member");
  const groups = [...new Set(shown.map((page) => screens[page].group))];
  return (
    <aside className="sidebar" data-compact={compact}>
      <div className="brand-row">
        <Home go={go} />
        {close ? (
          <IconButton label="Close navigation" onClick={close}>
            <X />
          </IconButton>
        ) : (
          <IconButton label={toggleLabel} onClick={toggle}>
            {compact ? <PanelLeftOpen /> : <PanelLeftClose />}
          </IconButton>
        )}
      </div>
      <nav aria-label="Main">
        {groups.map((group) => (
          <div key={group} role="group" aria-label={group}>
            {!compact && <div className="nav-label">{group}</div>}
            {shown
              .filter((key) => screens[key].group === group)
              .map((key) => {
                const { icon: Icon, title } = screens[key];
                return (
                  <button
                    key={key}
                    aria-current={page === key ? "page" : undefined}
                    aria-label={title}
                    title={compact ? title : undefined}
                    onClick={() => go(key)}
                  >
                    <Icon aria-hidden />
                    {!compact && title}
                  </button>
                );
              })}
          </div>
        ))}
      </nav>
      <footer>
        <button aria-label={google} title={google} onClick={() => settings("google")}>
          <span className="connection-dot" data-connected={session.connected} />
          {!compact && google}
        </button>
      </footer>
    </aside>
  );
}

function Drawer(props: Props) {
  const [open, setOpen] = useState(false);
  const trigger = useRef<HTMLButtonElement>(null);
  const drawer = useRef<HTMLDialogElement>(null);

  useLayoutEffect(() => {
    if (!open) return;
    const el = drawer.current!;
    el.showModal();
    return () => el.close();
  }, [open]);

  function close() {
    drawer.current?.close();
    setOpen(false);
    trigger.current?.focus({ preventScroll: true });
  }
  return (
    <>
      <header className="mobile-header">
        <Home go={props.go} />
        <Notifications {...props} />
        <UserMenu settings={props.settings} />
        <button
          className="icon"
          aria-label="Menu"
          ref={trigger}
          aria-expanded={open}
          aria-controls={open ? "drawer" : undefined}
          onClick={() => setOpen(true)}
        >
          <Menu />
        </button>
      </header>
      {open && (
        <dialog
          className="drawer"
          id="drawer"
          aria-label="Navigation"
          ref={drawer}
          onCancel={(event) => {
            event.preventDefault();
            close();
          }}
          onClick={(event) => {
            if (event.target === event.currentTarget) close();
          }}
        >
          <Sidebar
            {...props}
            close={close}
            compact={false}
            go={(target) => {
              close();
              props.go(target);
            }}
            settings={(tab) => {
              close();
              props.settings(tab);
            }}
          />
        </dialog>
      )}
    </>
  );
}

export function Navigation(props: Props) {
  return props.mobile ? <Drawer key={props.page} {...props} /> : <Sidebar {...props} />;
}
