import { useQuery } from "@tanstack/react-query";
import { ExternalLink } from "lucide-react";
import { message, ApiFailure } from "../../platform/api";
import { platformLinks } from "../../platform/openai";
import { useSession } from "../../providers/session";
import { ContextHint, State } from "../../shared/ui/controls";
import { useVariables, VariableRow } from "./variables";

// One OpenAI Platform key serves the whole of DayByDay. The host's environment holds the key, so this panel only
// reports whether it is there. Nobody types a key into the browser. The model and the reasoning level are variables, so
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
                For people who turn on email sorting, DayByDay asks OpenAI whether an incoming email
                needs a task, an event or nothing. It sends the sender, recipients, subject and up
                to 12,000 characters of the message text.
              </p>
            </div>
            <span className={current.ready ? "badge green" : "badge amber"}>
              {current.ready ? "Ready" : "Not ready"}
            </span>
          </div>
          {!current.ready && (
            <p role="alert">
              {message(new ApiFailure(0, current.problem ?? "openai_key_required"))}
            </p>
          )}
          <Choices />
          <ContextHint>
            One OpenAI Platform API key serves everyone on this installation, and only email sorting
            uses it. Set ENV_OPENAI_API_KEY in the host's environment, or run ./daybyday openai
            configure, then restart DayByDay. The model and reasoning level the host sets are used
            until you save your own here.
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

function Choices() {
  const { query, items } = useVariables();
  return (
    <div className="stack" role="group" aria-label="Model and reasoning level">
      <h3>Model and reasoning level</h3>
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
