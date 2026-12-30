import { useLayoutEffect } from "react";
import {
  Bot,
  HardDrive,
  LayoutDashboard,
  MessageSquareText,
  SlidersHorizontal,
  Users,
} from "lucide-react";
import { canLeaveDraft, useRoute } from "../../shared/lib/route";
import { OpenAiStatus } from "./openai";
import { Overview } from "./overview";
import { People } from "./people";
import { SmsAdminPage } from "./sms";
import { Storage } from "./storage";
import { Variables } from "./variables";

const tabs = [
  {
    id: "overview",
    name: "Overview",
    icon: LayoutDashboard,
    content: Overview,
    detail: "Accounts, services and host settings for this installation.",
  },
  {
    id: "people",
    name: "People",
    icon: Users,
    content: People,
    detail: "Manage sign-in and admin access without opening anyone’s private records.",
  },
  {
    id: "variables",
    name: "Variables",
    icon: SlidersHorizontal,
    content: Variables,
    detail: "Save one setting at a time. Changes apply to everyone within a few seconds.",
  },
  {
    id: "storage",
    name: "Storage",
    icon: HardDrive,
    content: Storage,
    detail: "Review file usage across all accounts and remove unused files.",
  },
  {
    id: "openai",
    name: "OpenAI",
    icon: Bot,
    content: OpenAiStatus,
    detail: "Choose models and daily limits. Each person decides what OpenAI may read.",
  },
  {
    id: "sms",
    name: "SMS",
    icon: MessageSquareText,
    content: SmsAdminPage,
    detail: "Manage text delivery, service numbers and costs across the installation.",
  },
];

export function AdminPage() {
  const {
    page,
    path: [tab],
    navigate,
  } = useRoute();
  const {
    id: current,
    name,
    detail,
    content: Content,
  } = tabs.find(({ id }) => id === tab) ?? tabs[0];
  useLayoutEffect(() => {
    if (page === "admin" && tab !== current) navigate([current], true);
  }, [current, navigate, page, tab]);
  return (
    <div className="admin-page stack">
      <nav className="admin-nav" aria-label="Admin">
        {tabs.map(({ id, name, icon: Icon }) => (
          <button
            key={id}
            aria-current={current === id ? "page" : undefined}
            onClick={() => {
              if (current !== id && canLeaveDraft()) navigate([id]);
            }}
          >
            <Icon aria-hidden />
            {name}
          </button>
        ))}
      </nav>
      <section className="admin-content stack" aria-label={name}>
        <header className="admin-heading">
          <h2>{name}</h2>
          <p>{detail}</p>
        </header>
        <Content />
      </section>
    </div>
  );
}
