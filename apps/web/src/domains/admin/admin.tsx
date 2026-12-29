import { useLayoutEffect } from "react";
import {
  Bot,
  HardDrive,
  LayoutDashboard,
  MessageSquareText,
  SlidersVertical,
  Users,
} from "lucide-react";
import { SettingsLayout } from "../../shared/layout/page-layouts";
import { useRoute } from "../../shared/lib/route";
import { OpenAiStatus } from "./openai";
import { Overview } from "./overview";
import { People } from "./people";
import { SmsAdminPage } from "./sms";
import { Storage } from "./storage";
import { Variables } from "./variables";

const tabs = [
  ["overview", "Overview", LayoutDashboard],
  ["variables", "Variables", SlidersVertical],
  ["people", "People", Users],
  ["storage", "Storage", HardDrive],
  ["openai", "OpenAI", Bot],
  ["sms", "SMS", MessageSquareText],
] as const;

// Everything an admin runs, in one place. The server refuses every request here from anyone else.
export function AdminPage() {
  const {
    page,
    path: [tab],
    navigate,
  } = useRoute();
  const current = tabs.find(([id]) => id === tab)?.[0] ?? tabs[0][0];
  useLayoutEffect(() => {
    if (page === "admin" && tab !== current) navigate([current], true);
  }, [current, navigate, page, tab]);
  return (
    <SettingsLayout
      label="Admin"
      nav={tabs.map(([id, name, Icon]) => (
        <button
          key={id}
          aria-current={current === id ? "page" : undefined}
          onClick={() => navigate([id])}
        >
          <Icon aria-hidden />
          {name}
        </button>
      ))}
    >
      {current === "overview" && <Overview open={(id) => navigate([id])} />}
      {current === "variables" && <Variables />}
      {current === "people" && <People />}
      {current === "storage" && <Storage />}
      {current === "openai" && <OpenAiStatus />}
      {current === "sms" && <SmsAdminPage />}
    </SettingsLayout>
  );
}
