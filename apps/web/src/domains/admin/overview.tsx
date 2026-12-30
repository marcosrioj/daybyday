import { useQuery } from "@tanstack/react-query";
import {
  ArrowUpRight,
  CircleCheck,
  HardDrive,
  Server,
  SlidersHorizontal,
  ToggleRight,
  Users,
  type LucideIcon,
} from "lucide-react";
import { useSession } from "../../providers/session";
import { State } from "../../shared/ui/controls";
import { CopyButton } from "../../shared/ui/copy-row";
import { RouteLink } from "../../shared/ui/route-link";
import { SectionTitle } from "../../shared/ui/section-title";
import { storageTotals } from "./storage";

function Metric({
  to,
  icon: Icon,
  title,
  value,
  note,
}: {
  to: string;
  icon: LucideIcon;
  title: string;
  value: string | number;
  note: string;
}) {
  return (
    <RouteLink page="admin" path={[to]} className="admin-metric" data-page={to}>
      <span className="icon-block">
        <Icon aria-hidden />
      </span>
      <span>{title}</span>
      <ArrowUpRight aria-hidden />
      <strong>{value}</strong>
      <small>{note}</small>
    </RouteLink>
  );
}

function Switch({ label, on }: { label: string; on: boolean }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>
        <span className={on ? "badge green" : "badge"}>
          {on && <CircleCheck aria-hidden />}
          {on ? "On" : "Off"}
        </span>
      </dd>
    </div>
  );
}

export function Overview() {
  const { api } = useSession();
  const overview = useQuery({ queryKey: ["admin", "overview"], queryFn: api.adminOverview });
  const data = overview.data;
  if (!data)
    return <State pending={overview.isPending} error={overview.isError} retry={overview.refetch} />;
  const { deployment, storage } = data;
  const { size, files } = storageTotals(storage);
  return (
    <State pending={overview.isPending} error={overview.isError} retry={overview.refetch} keep>
      <div className="admin-metrics">
        <Metric
          to="people"
          icon={Users}
          title="People"
          value={data.users}
          note={
            Number(data.disabledUsers) ? data.disabledUsers + " disabled" : "All accounts enabled"
          }
        />
        <Metric
          to="variables"
          icon={SlidersHorizontal}
          title="Saved variables"
          value={data.savedVariables}
          note="Set in DayByDay"
        />
        <Metric
          to="storage"
          icon={HardDrive}
          title="File storage"
          value={size}
          note={
            !storage.configured
              ? "Not configured"
              : !storage.reachable
                ? "Not answering"
                : files + (files === 1 ? " file" : " files")
          }
        />
      </div>
      <div className="admin-pair">
        <section className="panel stack">
          <SectionTitle title="Access and services" icon={ToggleRight} tone="green" />
          <dl className="admin-facts">
            <Switch label="Sign-up" on={data.signupOpen} />
            <Switch label="Assistant access" on={data.oAuthEnabled} />
            <div>
              <dt>Assistant connections</dt>
              <dd>{data.assistantConnections}</dd>
            </div>
            <Switch label="Provider sync" on={data.syncEnabled} />
            <div>
              <dt>File storage</dt>
              <dd className={!storage.reachable ? "danger" : ""}>
                {!storage.configured
                  ? "Not configured"
                  : storage.reachable
                    ? `Ready (${storage.location})`
                    : "Not answering"}
              </dd>
            </div>
          </dl>
        </section>
        <section className="panel stack">
          <SectionTitle title="Host settings" icon={Server} tone="cyan">
            <span className="badge">Read-only</span>
          </SectionTitle>
          <dl className="admin-host" aria-label="Host settings">
            {[
              ["Browser address", deployment.webOrigin],
              ["Assistant address", deployment.mcpOrigin],
            ].map(([label, address]) => (
              <div key={label}>
                <dt>{label}</dt>
                <dd>
                  <code>{address || "—"}</code>
                  {address && <CopyButton label={label.toLowerCase()} value={address} />}
                </dd>
              </div>
            ))}
            <div>
              <dt>Private assistant port</dt>
              <dd>
                <code>{deployment.mcpPort}</code>
              </dd>
            </div>
          </dl>
          <p className="hint">
            Change these values on the host using the <code>daybyday</code> command.
          </p>
        </section>
      </div>
    </State>
  );
}
