import {
  SlidersHorizontal,
  DatabaseBackup,
  KeyRound,
  CalendarDays,
  Mail,
  Bot,
  ShieldCheck,
} from "lucide-react";
import { useLayoutEffect } from "react";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import type { GoogleResult } from "../../platform/google";
import { SettingsLayout } from "../../shared/layout/page-layouts";
import { useRoute, visit } from "../../shared/lib/route";
import { TimeZoneField } from "../../shared/ui/search-select";
import { ThemePicker } from "../../shared/ui/theme-picker";
import { BackupSettings } from "./backups";
import { GoogleSettings } from "./google";
import { MailSettings } from "./mail";
import { McpSettings } from "./mcp";
import { MemberGoogle } from "./member-google";
import { OpenAiSettings } from "./openai";
import { PrivacySettings } from "./privacy";

const tabs = [
  ["google", "Google", CalendarDays],
  ["mail", "Mail", Mail],
  ["openai", "OpenAI", Bot],
  ["mcp", "MCP access", KeyRound],
  ["backups", "Backups", DatabaseBackup],
  ["privacy", "Privacy", ShieldCheck],
  ["preferences", "Preferences", SlidersHorizontal],
] as const;
// A member keeps their own Google account, Gmail, OpenAI key, assistant connections, backups and preferences.
// Running the installation (variables, people and storage) lives in Admin and belongs to the owner.
const memberTabs = new Set<string>([
  "google",
  "mail",
  "openai",
  "mcp",
  "backups",
  "privacy",
  "preferences",
]);
export function Settings({ feedback, dismiss }: { feedback: GoogleResult; dismiss: () => void }) {
  const {
    page,
    path: [tab],
    navigate,
  } = useRoute();
  const { session } = useSession();
  const member = session.role === "member";
  const visible = tabs.filter(([id]) => !member || memberTabs.has(id));
  // Links from before the OpenAI settings still open them.
  const wanted = tab === "chatgpt" ? "openai" : tab;
  const current = visible.find(([id]) => id === wanted)?.[0] ?? visible[0][0];
  // People moved to Admin. An old link opens it there for the owner.
  const moved = tab === "users" && !member;
  useLayoutEffect(() => {
    if (page !== "settings") return;
    if (moved) visit("admin", ["people"], true);
    else if (tab !== current && tab !== "overlay") navigate([current], true);
  }, [current, moved, navigate, page, tab]);
  return (
    <SettingsLayout
      nav={visible.map(([id, name, Icon]) => (
        <button
          key={id}
          aria-current={current === id ? "page" : undefined}
          onClick={() => {
            dismiss();
            navigate([id]);
          }}
        >
          <Icon aria-hidden />
          {name}
        </button>
      ))}
    >
      {current === "google" &&
        (member ? <MemberGoogle /> : <GoogleSettings feedback={feedback} dismiss={dismiss} />)}
      {current === "mail" && <MailSettings />}
      {current === "openai" && <OpenAiSettings />}
      {current === "mcp" && <McpSettings />}
      {current === "backups" && <BackupSettings />}
      {current === "privacy" && <PrivacySettings />}
      {current === "preferences" && <Preferences />}
    </SettingsLayout>
  );
}
function Preferences() {
  const { zone, setZone } = useLocale();
  return (
    <>
      <section className="panel">
        <div>
          <h2>Appearance</h2>
          <p>
            Follow this device or always use a light or dark theme. The choice is saved in this
            browser.
          </p>
        </div>
        <ThemePicker />
      </section>
      <section className="panel">
        <div>
          <h2>Dates and times</h2>
          <p>This browser displays events and activity in your selected time zone.</p>
        </div>
        <div className="grid">
          <TimeZoneField
            value={zone}
            onChange={setZone}
            description="Search by city or region. The selection is saved in this browser."
          />
        </div>
      </section>
      <section className="panel">
        <h2>Keyboard shortcuts</h2>
        <dl className="data">
          <div>
            <dt>Search</dt>
            <dd>
              <kbd>Ctrl + K</kbd> or <kbd>⌘ + K</kbd>
            </dd>
          </div>
          <div>
            <dt>Close a dialog</dt>
            <dd>
              <kbd>Esc</kbd>
            </dd>
          </div>
        </dl>
      </section>
    </>
  );
}
