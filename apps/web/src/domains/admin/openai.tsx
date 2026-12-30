import { useQuery } from "@tanstack/react-query";
import { ExternalLink, Plug, SlidersHorizontal } from "lucide-react";
import { message, ApiFailure } from "../../platform/api";
import { effortLabel, platformLinks } from "../../platform/openai";
import { useSession } from "../../providers/session";
import type { OpenAiStatus as Status } from "../../shared/types/contracts";
import { State } from "../../shared/ui/controls";
import { SectionTitle } from "../../shared/ui/section-title";
import { useVariables, VariableList } from "./variables";

const uses = [
  ["email", "Email"],
  ["sms", "Text messages"],
] as const;

// Report the host configuration without contacting OpenAI or exposing the key.
function Connection({ status }: { status: Status }) {
  const count = uses.filter(([use]) => status[use].ready).length;
  const problems = new Set(
    uses.flatMap(([use]) =>
      status[use].ready ? [] : [status[use].problem ?? "openai_key_required"],
    ),
  );
  return (
    <section className="panel stack">
      <SectionTitle title="Connection" icon={Plug} tone="green">
        <span className={count === uses.length ? "badge green" : "badge amber"}>
          {count === uses.length ? "Ready" : count ? "Partly ready" : "Not ready"}
        </span>
      </SectionTitle>
      {[...problems].map((code) => (
        <p key={code} role="alert">
          {message(new ApiFailure(0, code))}
        </p>
      ))}
      <dl className="data">
        {uses.map(([use, name]) => (
          <div key={use}>
            <dt>{name}</dt>
            <dd>
              {status[use].ready
                ? `${status[use].model}, reasoning: ${effortLabel(status[use].effort ?? "")}`
                : "Not ready"}
            </dd>
          </div>
        ))}
      </dl>
      <div className="between">
        <p className="hint">
          The host supplies one <code>ENV_OPENAI_API_KEY</code> for everyone. To change it, run{" "}
          <code>./daybyday openai configure</code> on the host and restart DayByDay.
        </p>
        <div className="actions">
          {(
            [
              ["keys", "API keys"],
              ["limits", "Limits"],
              ["usage", "Usage"],
            ] as const
          ).map(([key, name]) => (
            <a
              key={key}
              className="admin-link"
              href={platformLinks[key]}
              target="_blank"
              rel="noopener noreferrer"
            >
              {name} <ExternalLink aria-hidden />
            </a>
          ))}
        </div>
      </div>
    </section>
  );
}

export function OpenAiStatus() {
  const { api } = useSession();
  const status = useQuery({
    queryKey: ["openai"],
    queryFn: ({ signal }) => api.openAi(signal),
  });
  const { query, items } = useVariables();
  return (
    <section className="stack" aria-label="OpenAI connection">
      <State
        pending={status.isPending}
        error={status.isError}
        retry={status.refetch}
        keep={!!status.data}
      >
        {status.data && <Connection status={status.data} />}
      </State>
      <section className="panel stack" role="group" aria-label="Models and reasoning levels">
        <SectionTitle
          title="Models, reasoning and daily limits"
          icon={SlidersHorizontal}
          tone="violet"
        />
        <p>
          Text messages use the email settings unless you choose others. Limits apply per person
          across all accounts and reset at midnight UTC.
        </p>
        <State
          pending={query.isPending}
          error={query.isError}
          retry={query.refetch}
          keep={!!query.data}
        >
          <VariableList items={items.filter((item) => item.group === "OpenAI")} />
        </State>
      </section>
    </section>
  );
}
