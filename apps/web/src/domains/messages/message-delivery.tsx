import { useQuery } from "@tanstack/react-query";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import type { Message } from "../../shared/types/contracts";
import { ContextHint, Dialog, State } from "../../shared/ui/controls";
import { originText, reasonText, stateOf, stepText } from "./message-text";
import { useMoney } from "../sms/use-sms";

// What is known about one message on its way: each request to the provider and each report about it. A message has more
// than one request only when the provider had refused the earlier ones.
export function MessageDelivery({ message, close }: { message: Message; close: () => void }) {
  const { api } = useSession();
  const { stamp } = useLocale();
  const money = useMoney();
  const query = useQuery({
    queryKey: ["messages", "delivery", message.id],
    queryFn: ({ signal }) => api.messageDelivery(message.id, signal),
    refetchInterval: 10_000,
  });
  const delivery = query.data;
  const { channel } = message;
  const email = channel === "email";
  const state = stateOf(delivery?.state ?? message.state, channel);
  const reason = delivery ? delivery.reason : message.reason;
  return (
    <Dialog title="Delivery" close={close}>
      <div className="stack">
        <div>
          <span className={("badge " + state.tone).trim()}>{state.label}</span>
          <p>{state.detail}</p>
          {reason && <p>{reasonText(reason, channel)}</p>}
        </div>
        <State pending={query.isPending} error={query.isError} retry={query.refetch}>
          {delivery && (
            <>
              <dl className="data">
                {delivery.maskedDestination && (
                  <div>
                    <dt>To</dt>
                    <dd>{delivery.maskedDestination}</dd>
                  </div>
                )}
                {!email && (
                  <>
                    <div>
                      <dt>Segments</dt>
                      <dd>{Number(message.segments)}</dd>
                    </div>
                    <div>
                      <dt>{message.priceMicros == null ? "Estimated cost" : "Provider’s price"}</dt>
                      <dd>
                        {money(message.priceMicros ?? message.estimateMicros, message.currency)}
                      </dd>
                    </div>
                  </>
                )}
                {delivery.notBeforeUtc && !delivery.attempts.length && (
                  <div>
                    <dt>Not before</dt>
                    <dd>{stamp(delivery.notBeforeUtc)}</dd>
                  </div>
                )}
                {delivery.expiresUtc && (
                  <div>
                    <dt>No longer sent after</dt>
                    <dd>{stamp(delivery.expiresUtc)}</dd>
                  </div>
                )}
              </dl>
              {delivery.attempts.map((attempt, index) => (
                <section key={attempt.createdUtc + index} aria-label={"Request " + (index + 1)}>
                  <h3>
                    Request {index + 1} · {stamp(attempt.createdUtc)}
                  </h3>
                  {attempt.transitions.length ? (
                    <ol className="message-steps">
                      {attempt.transitions.map((step) => (
                        <li key={step.status + step.timeUtc}>
                          <strong>{stepText(step.status, channel)}</strong>
                          <small>
                            <time dateTime={step.timeUtc}>{stamp(step.timeUtc)}</time>
                            {originText(step.source) && ` · ${originText(step.source)}`}
                            {step.errorCode != null && ` · code ${step.errorCode}`}
                          </small>
                        </li>
                      ))}
                    </ol>
                  ) : (
                    <p>
                      {attempt.state === "unknown"
                        ? "It was not confirmed. DayByDay looks it up and does not send it again."
                        : "Nothing is known about it yet."}
                    </p>
                  )}
                  {attempt.conflicted && (
                    <p role="status">
                      The provider reported two different results, so DayByDay asks it which one is
                      right.
                    </p>
                  )}
                </section>
              ))}
              {!delivery.attempts.length && (
                <p>It was not given to {email ? "your mail service" : "the provider"}.</p>
              )}
              <ContextHint>
                {email
                  ? "A mail service says that it took an email, and sends a message back when it cannot deliver it. Nothing says whether someone read it."
                  : "Reports can arrive late or not at all. They do not tell you whether someone read a message."}
              </ContextHint>
            </>
          )}
        </State>
      </div>
    </Dialog>
  );
}
