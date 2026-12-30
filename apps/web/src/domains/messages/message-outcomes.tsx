import { Settings2 } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import type { Message, MessageThreadSummary } from "../../shared/types/contracts";
import { RouteLink } from "../../shared/ui/route-link";
import { actorText, reasonText, resultText, settingFor, stageText } from "./message-text";

type Place = { reason: string; channel: string; accountId?: string };

// The page of the settings that has the choice behind a reason, opened at the account that it is about.
export function SettingsLink({ reason, channel, accountId }: Place) {
  const place = settingFor(reason);
  if (!place) return null;
  const [path, words] = {
    ai: [["messages", "ai", accountId ?? channel], "AI settings"],
    accounts: [["messages"], "Message settings"],
    sms: [["messages", "sms"], "SMS settings"],
  }[place] as [string[], string];
  return (
    <RouteLink page="settings" path={path} className="record-link">
      <Settings2 aria-hidden />
      {words}
    </RouteLink>
  );
}

// What DayByDay did with a message that arrived, step by step: who decided, when, and why nothing more came of it. How far
// a message came on its way to somebody is something else, and stands under Delivery.
export function MessageOutcomes({
  message,
  thread,
}: {
  message: Message;
  thread?: MessageThreadSummary;
}) {
  const { stamp } = useLocale();
  const { channel, outcomes } = message;
  const last = outcomes.at(-1);
  if (!last) return null;
  return (
    <details className="message-outcomes">
      <summary>What DayByDay did · {resultText(last)}</summary>
      <ol className="message-steps">
        {outcomes.map((outcome) => (
          <li key={outcome.stage}>
            <strong>
              {stageText(outcome.stage)} · {resultText(outcome)}
            </strong>
            {outcome.reason && <p>{reasonText(outcome.reason, channel, true)}</p>}
            <small>
              <time dateTime={outcome.finishedUtc ?? outcome.startedUtc}>
                {stamp(outcome.finishedUtc ?? outcome.startedUtc)}
              </time>{" "}
              · {actorText(outcome)}
            </small>
            {outcome.reason && (
              <SettingsLink
                reason={outcome.reason}
                channel={channel}
                accountId={thread?.account?.id}
              />
            )}
          </li>
        ))}
      </ol>
    </details>
  );
}
