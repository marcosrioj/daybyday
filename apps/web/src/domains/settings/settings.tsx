import {
  DatabaseBackup,
  KeyRound,
  LockKeyhole,
  Mail,
  Plug,
  ShieldCheck,
  SlidersHorizontal,
} from "lucide-react";
import { useLayoutEffect } from "react";
import type { ConsentOutcome } from "../../platform/providers";
import { useLocale } from "../../providers/preferences";
import { SettingsLayout } from "../../shared/layout/page-layouts";
import { useRoute } from "../../shared/lib/route";
import { TimeZoneField } from "../../shared/ui/search-select";
import { ThemePicker } from "../../shared/ui/theme-picker";
import { BackupSettings } from "./backups";
import { EncryptionSettings } from "./encryption";
import { IntegrationSettings } from "./integrations";
import { MailSettings } from "./mail";
import { McpSettings } from "./mcp";
import { PrivacySettings } from "./privacy";
import { SmsSettings } from "../sms/sms-settings";

// Every user has the same settings. Running the installation lives in Admin.
const tabs = [
  ["integrations", "Integrations", Plug],
  ["mail", "Mail", Mail],
  ["mcp", "MCP access", KeyRound],
  ["encryption", "Encryption", LockKeyhole],
  ["backups", "Backups", DatabaseBackup],
  ["privacy", "Privacy", ShieldCheck],
  ["preferences", "Preferences", SlidersHorizontal],
] as const;

export function Settings({
  outcome,
  dismiss,
}: {
  outcome: ConsentOutcome | null;
  dismiss: () => void;
}) {
  const {
    page,
    path: [tab, section],
    navigate,
  } = useRoute();
  const current = tabs.find(([id]) => id === tab)?.[0] ?? tabs[0][0];
  useLayoutEffect(() => {
    if (page === "settings" && tab !== current && tab !== "overlay") navigate([current], true);
  }, [current, navigate, page, tab]);
  return (
    <SettingsLayout
      nav={tabs.map(([id, name, Icon]) => (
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
      {current === "integrations" &&
        (section === "sms" ? (
          <SmsSettings />
        ) : (
          <IntegrationSettings outcome={outcome} dismiss={dismiss} />
        ))}
      {current === "mail" && <MailSettings />}
      {current === "mcp" && <McpSettings />}
      {current === "encryption" && <EncryptionSettings />}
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
