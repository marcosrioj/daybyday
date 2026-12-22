import { useQuery } from "@tanstack/react-query";
import { ExternalLink } from "lucide-react";
import { message, ApiFailure } from "../../platform/api";
import { effortLabel, platformLinks } from "../../platform/openai";
import { useSession } from "../../providers/session";
import { ContextHint, State } from "../../shared/ui/controls";

// One OpenAI Platform key serves the whole of DayByDay. The host's environment holds the key and the model, so this
// panel only reports whether they work. Nobody types a key into the browser.
export function OpenAiSettings() {
  const { api, session } = useSession();
  const owner = session.role !== "member";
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
                DayByDay asks OpenAI whether an incoming email needs a task, an event or nothing. It
                sends the sender, recipients, subject and up to 12,000 characters of the message
                text.
              </p>
            </div>
            <span className={current.ready ? "badge green" : "badge amber"}>
              {current.ready ? "Ready" : "Not ready"}
            </span>
          </div>
          {current.ready ? (
            <dl className="data">
              <div>
                <dt>Model</dt>
                <dd>{current.model}</dd>
              </div>
              <div>
                <dt>Reasoning level</dt>
                <dd>{current.effort ? effortLabel(current.effort) : "Model default"}</dd>
              </div>
            </dl>
          ) : (
            <p role="alert">
              {message(new ApiFailure(0, current.problem ?? "openai_key_required"))}
            </p>
          )}
          <ContextHint>
            {owner
              ? "One OpenAI Platform API key serves everyone on this installation. Set DAY_OPENAI_API_KEY and DAY_OPENAI_MODEL (and optionally DAY_OPENAI_REASONING) in the host's environment, or run ./daybyday openai configure, then restart DayByDay."
              : "The person who runs DayByDay chooses the OpenAI key and model for this installation. You have nothing to set up."}
          </ContextHint>
          {owner && (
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
          )}
        </section>
      )}
    </State>
  );
}
