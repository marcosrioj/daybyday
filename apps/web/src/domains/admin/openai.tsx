import { useQuery } from "@tanstack/react-query";
import { ExternalLink } from "lucide-react";
import { message, ApiFailure } from "../../platform/api";
import { effortLabel, platformLinks } from "../../platform/openai";
import { useSession } from "../../providers/session";
import type { OpenAiStatus as Status } from "../../shared/types/contracts";
import { ContextHint, State } from "../../shared/ui/controls";
import { useVariables, VariableRow } from "./variables";

const uses = [
  ["mail", "Email sorting"],
  ["sms", "Text messages"],
] as const;

// One OpenAI Platform key serves the whole of DayByDay. The host's environment holds the key, so this panel only
// reports whether it is there. Nobody types a key into the browser. The models and the reasoning levels are variables, so
// an admin can change them here or under Variables.
export function OpenAiStatus() {
  const { api } = useSession();
  const status = useQuery({
    queryKey: ["openai"],
    queryFn: ({ signal }) => api.openAi(signal),
  });
  const current = status.data;
  return (
    <State pending={status.isPending} error={status.isError} retry={status.refetch}>
      {current && (
        <section className="panel stack" aria-label="OpenAI connection">
          <div className="between">
            <div>
              <h2>OpenAI</h2>
              <p>
                Each person turns on what they want. For email sorting, DayByDay asks OpenAI whether
                an incoming email needs a task, an event or nothing. For text messages, it asks what
                a reply in somebody’s own words answers.
              </p>
            </div>
            <Badge status={current} />
          </div>
          <Problems status={current} />
          <dl className="data">
            {uses.map(([use, name]) => (
              <div key={use}>
                <dt>{name}</dt>
                <dd>
                  {current[use].ready
                    ? `${current[use].model}, reasoning: ${effortLabel(current[use].effort ?? "")}`
                    : "Not ready"}
                </dd>
              </div>
            ))}
          </dl>
          <Choices />
          <ContextHint>
            One OpenAI Platform API key serves everyone on this installation, for email sorting and
            for text messages. Set ENV_OPENAI_API_KEY in the host's environment, or run ./daybyday
            openai configure, then restart DayByDay. Text messages use the model and the reasoning
            level of email until you choose others for them. What the host sets is used until you
            save your own here.
          </ContextHint>
          <div className="actions">
            <a
              className="provider-link"
              href={platformLinks.keys}
              target="_blank"
              rel="noopener noreferrer"
            >
              API keys <ExternalLink aria-hidden />
            </a>
            <a
              className="provider-link"
              href={platformLinks.limits}
              target="_blank"
              rel="noopener noreferrer"
            >
              Limits <ExternalLink aria-hidden />
            </a>
            <a
              className="provider-link"
              href={platformLinks.usage}
              target="_blank"
              rel="noopener noreferrer"
            >
              Usage <ExternalLink aria-hidden />
            </a>
          </div>
        </section>
      )}
    </State>
  );
}

const ready = (status: Status) => uses.filter(([use]) => status[use].ready).length;

function Badge({ status }: { status: Status }) {
  const count = ready(status);
  return (
    <span className={count === uses.length ? "badge green" : "badge amber"}>
      {count === uses.length ? "Ready" : count ? "Partly ready" : "Not ready"}
    </span>
  );
}

// The same problem of both uses is told once.
function Problems({ status }: { status: Status }) {
  const problems = new Set(
    uses.flatMap(([use]) =>
      status[use].ready ? [] : [status[use].problem ?? "openai_key_required"],
    ),
  );
  return [...problems].map((code) => (
    <p key={code} role="alert">
      {message(new ApiFailure(0, code))}
    </p>
  ));
}

function Choices() {
  const { query, items } = useVariables();
  return (
    <div className="stack" role="group" aria-label="Models and reasoning levels">
      <h3>Models and reasoning levels</h3>
      <State pending={query.isPending} error={query.isError} retry={query.refetch}>
        <ul className="stack">
          {items
            .filter((item) => item.group === "OpenAI")
            .map((item) => (
              <VariableRow key={item.name + ":" + item.value + ":" + item.source} item={item} />
            ))}
        </ul>
      </State>
    </div>
  );
}
