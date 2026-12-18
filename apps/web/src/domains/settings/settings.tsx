import { useState } from "react";
import { useLocale } from "../../providers/preferences";
import type { GoogleResult } from "../../platform/google";
import { SettingsLayout } from "../../shared/layout/page-layouts";
import { ZonePicker } from "../../shared/ui/controls";
import { BackupSettings } from "./backups";
import { GoogleSettings } from "./google";
import { McpSettings } from "./mcp";

const tabs = ["Google", "MCP access", "Backups", "Preferences"] as const;
export function Settings({ feedback, dismiss }: { feedback: GoogleResult; dismiss: () => void }) {
  const [current, setCurrent] = useState<(typeof tabs)[number]>("Google");
  return (
    <SettingsLayout
      nav={tabs.map((name) => (
        <button
          key={name}
          aria-current={current === name ? "page" : undefined}
          onClick={() => {
            dismiss();
            setCurrent(name);
          }}
        >
          {name}
        </button>
      ))}
    >
      {current === "Google" && <GoogleSettings feedback={feedback} dismiss={dismiss} />}
      {current === "MCP access" && <McpSettings />}
      {current === "Backups" && <BackupSettings />}
      {current === "Preferences" && <Preferences />}
    </SettingsLayout>
  );
}
function Preferences() {
  const { zone, setZone } = useLocale();
  return (
    <>
      <section className="panel">
        <div>
          <h2>Dates and times</h2>
          <p>
            This browser displays events and activity in your selected time zone. Each routine keeps
            its own time zone.
          </p>
        </div>
        <div className="grid">
          <ZonePicker zone={zone} onChange={setZone} />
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
