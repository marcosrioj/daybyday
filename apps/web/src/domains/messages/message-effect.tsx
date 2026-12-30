import type { ReactNode } from "react";
import { ArrowRight, Bot, Check, X } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useWrite } from "../../providers/session";
import type { Schema, MessageEffect as Effect, Message } from "../../shared/types/contracts";
import { useUndo } from "../planning/undo";
import { ItemChip } from "./thread-row";

const nameOf = (kind?: string | null) =>
  kind === "task" ? "task" : kind === "event" ? "event" : "task or event";

// Who did what because of a message. A change to something that exists is made by the user and by nobody else.
function words(outcome: string, kind: string | null | undefined, isNew: boolean) {
  switch (outcome) {
    case "offered":
      return `OpenAI suggests a new ${nameOf(kind)}. Nothing is added until you say so.`;
    case "created":
      return "OpenAI added";
    case "linked":
      return "OpenAI linked this to";
    case "suggested":
      return "OpenAI suggests a change to";
    case "applied":
      return isNew ? "You added" : "You changed";
    case "dismissed":
      return isNew ? "You did not add what OpenAI suggested." : "You dismissed a change to";
    default:
      return "This is about";
  }
}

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
function Change({ effect, change }: { effect: Effect; change: Schema["MessageChangeDto"] }) {
  const when = useWhen();
  return (
    <dl className="message-change">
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

// Everything that a new task or event would hold.
function Offer({ kind, offer }: { kind?: string | null; offer: Schema["MessageOfferDto"] }) {
  const when = useWhen();
  return (
    <dl className="message-change">
      <Row name="Title">{offer.title}</Row>
      <Row name={kind === "task" ? "Due" : "When"}>{when(offer)}</Row>
      {offer.location && <Row name="Where">{offer.location}</Row>}
      {offer.notes && <Row name="Description">{offer.notes}</Row>}
    </dl>
  );
}

// What became of a message in the planner. A suggestion shows everything that it would change, and one tap decides.
export function MessageEffect({ message, effect }: { message: Message; effect: Effect }) {
  const { api, write, busy, error } = useWrite();
  const { itemKind, itemId, title, startUtc, date, change, offer, outcome } = effect;
  const waits = outcome === "suggested" || outcome === "offered";
  const isNew = message.outcomes.some(({ status }) => status === "offered");
  const undo = useUndo();
  const decide = (apply: boolean) =>
    void write(
      () => api.decideMessageSuggestion(message.id, apply, change?.version ?? null),
      (operation) => {
        if (apply && operation && (itemKind === "task" || itemKind === "event"))
          undo({ kind: itemKind, id: itemId ?? "", operation });
      },
    );
  return (
    <div className="message-effect" data-waits={waits || undefined}>
      <div className="message-about">
        <span>
          <Bot aria-hidden /> {words(outcome, itemKind, isNew)}
        </span>
        {itemKind && itemId && (
          <ItemChip
            item={{
              ...{ itemKind, itemId, startUtc, date },
              title: title ?? "",
              itemRemoved: title === null,
            }}
          />
        )}
      </div>
      {offer && <Offer kind={itemKind} offer={offer} />}
      {change && <Change effect={effect} change={change} />}
      {error && <p role="alert">{error}</p>}
      {waits && (
        <div className="actions">
          {(change || offer) && (
            <button className="primary" disabled={busy} onClick={() => decide(true)}>
              <Check aria-hidden />
              {offer ? `Add ${nameOf(itemKind)}` : "Apply change"}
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
