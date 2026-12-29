import type { ReactNode } from "react";
import { ArrowRight, Bot, Check, X } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import type { Schema, SmsEffect as Effect, SmsMessage } from "../../shared/types/contracts";
import { ItemChip } from "./thread-row";

// Who did what because of a message. A change to something that exists is made by the user and by nobody else.
const outcomes = new Map([
  ["created", "OpenAI added"],
  ["linked", "OpenAI linked this to"],
  ["suggested", "OpenAI suggests a change to"],
  ["applied", "You changed"],
  ["dismissed", "You dismissed a change to"],
]);

type Time = Pick<Effect, "startUtc" | "endUtc" | "date">;

// A day, and for something with a time also from when to when.
function useWhen() {
  const { intl } = useLocale();
  const day = { weekday: "short", month: "short", day: "numeric" } as const;
  const time = { ...day, hour: "numeric", minute: "2-digit" } as const;
  return ({ startUtc, endUtc, date }: Time) =>
    startUtc
      ? endUtc && endUtc > startUtc
        ? intl.formatDateTimeRange(startUtc, endUtc, time)
        : intl.formatDate(startUtc, time)
      : date
        ? intl.formatDate(date + "T12:00:00Z", { ...day, timeZone: "UTC" })
        : "No date";
}

function Row({ name, before, children }: { name: string; before?: string; children: ReactNode }) {
  return (
    <div>
      <dt>{name}</dt>
      <dd>
        {before && (
          <>
            <span className="sr-only">From</span> <del>{before}</del> <ArrowRight aria-hidden />{" "}
            <span className="sr-only">to</span>{" "}
          </>
        )}
        <ins>{children}</ins>
      </dd>
    </div>
  );
}

// What is different, each line with what it is now. The words of a note go to the end of the description.
function Change({ effect, change }: { effect: Effect; change: Schema["SmsChangeDto"] }) {
  const when = useWhen();
  return (
    <dl className="sms-change">
      {(change.startUtc || change.date) && (
        <Row name={effect.itemKind === "task" ? "Due" : "When"} before={when(effect)}>
          {when(change)}
        </Row>
      )}
      {change.location && (
        <Row name="Where" before={effect.location || undefined}>
          {change.location}
        </Row>
      )}
      {change.note && <Row name="Added to the description">{change.note}</Row>}
    </dl>
  );
}

// What became of a message in the planner. A suggestion shows everything that it would change, and one tap decides.
export function SmsEffect({ message, effect }: { message: SmsMessage; effect: Effect }) {
  const { api, write, busy, error } = useWrite();
  const { itemKind, itemId, title, startUtc, date, change, outcome } = effect;
  const waits = outcome === "suggested";
  const decide = (apply: boolean) =>
    void write(() => api.decideSmsSuggestion(message.id, apply, change?.version ?? null));
  return (
    <div className="sms-effect" data-waits={waits || undefined}>
      <div className="sms-about">
        <span>
          <Bot aria-hidden /> {outcomes.get(outcome) ?? "This is about"}
        </span>
        <ItemChip
          item={{
            ...{ itemKind, itemId, startUtc, date },
            title: title ?? "",
            itemRemoved: title === null,
          }}
        />
      </div>
      {change && <Change effect={effect} change={change} />}
      {error && <p role="alert">{error}</p>}
      {waits && (
        <div className="actions">
          {change && (
            <button className="primary" disabled={busy} onClick={() => decide(true)}>
              <Check aria-hidden />
              Apply change
            </button>
          )}
          <button disabled={busy} onClick={() => decide(false)}>
            <X aria-hidden />
            Dismiss
          </button>
        </div>
      )}
    </div>
  );
}
