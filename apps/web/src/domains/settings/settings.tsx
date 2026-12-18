import { useState } from "react";
import { localInterface } from "../../shared/constants/app";
import { useLocale } from "../../providers/preferences";
import { SettingsLayout } from "../../shared/layout/page-layouts";
import { ZonePicker } from "../../shared/ui/controls";
import { Backups } from "./backups";
import { Connections } from "./connections";
import { McpAccess } from "./mcp-access";
import { Security } from "./security";

const sections = [
  { name: "Preferences", component: Preferences },
  { name: "Security", component: Security },
  { name: "Backups", component: Backups },
  { name: "Integrations", component: Connections },
  { name: "MCP access", component: McpAccess },
].filter(({ name }) => localInterface || ["Preferences", "Integrations"].includes(name));

export function Settings({ initial }: { initial: string }) {
  const [current, setCurrent] = useState(initial);

  return (
    <SettingsLayout
      nav={sections.map(({ name }) => (
        <button
          key={name}
          aria-current={current === name ? "page" : undefined}
          onClick={() => setCurrent(name)}
        >
          {name}
        </button>
      ))}
    >
      {sections.map(({ name, component: Content }) =>
        name === current ? <Content key={name} /> : null,
      )}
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
            This browser uses your time zone to display tasks and events. Each routine keeps its own
            time zone.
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
