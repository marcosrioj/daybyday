import { useLayoutEffect, useRef, useState } from "react";
import {
  Activity,
  CalendarDays,
  Menu,
  MessageSquareText,
  MessagesSquare,
  PanelLeftClose,
  PanelLeftOpen,
  ServerCog,
  Settings2,
  Sun,
  X,
} from "lucide-react";
import { useSession } from "../providers/session";
import { useConnections } from "../domains/settings/use-integrations";
import { messagesOn, useMessages } from "../domains/messages/use-messages";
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
  messages: {
    title: "Messages",
    icon: MessageSquareText,
    group: "Modules",
    detail: "Email and text conversations, drafts and suggested changes to tasks and events.",
  },
  questions: {
    title: "Memory",
    icon: MessagesSquare,
    group: "Modules",
    detail: "Keep what assistants should know as questions and answers, grouped by tags.",
  },
  activity: {
    title: "Activity",
    icon: Activity,
    group: "Account",
    detail: "Review changes, inspect interactions and add details to the log.",
  },
  admin: {
    title: "Admin",
    icon: ServerCog,
    group: "Administration",
    detail: "Manage people, variables, file storage, OpenAI and SMS for this installation.",
  },
  settings: {
    title: "Settings",
    icon: Settings2,
    group: "Account",
    detail:
      "Manage integrations, messages, MCP access, encryption, backups, privacy and display preferences.",
  },
};
// Only an admin sees Admin, and the server refuses it to anyone else. Messages shows where the installation has them.
export const visiblePages = (admin: boolean, messages: boolean) =>
  pages.filter((page) => (page === "admin" ? admin : page !== "messages" || messages));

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
  const { connected, label } = useConnections();
  const status = useMessages().data;
  const messages = messagesOn(status);
  const waiting = messages ? Number(status?.waiting) : 0;
  const shown = visiblePages(session.role === "admin", messages);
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
                const count = key === "messages" ? waiting : 0;
                return (
                  <button
                    key={key}
                    aria-current={page === key ? "page" : undefined}
                    aria-label={count ? `${title}, ${count} waiting for you` : title}
                    title={compact ? title : undefined}
                    onClick={() => go(key)}
                  >
                    <Icon aria-hidden />
                    {!compact && title}
                    {count > 0 && <span className="nav-count">{count}</span>}
                  </button>
                );
              })}
          </div>
        ))}
      </nav>
      <footer>
        <button aria-label={label} title={label} onClick={() => settings("integrations")}>
          <span className="connection-dot" data-connected={connected} />
          {!compact && label}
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
