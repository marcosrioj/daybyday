import { Forward, PencilLine, Reply, RotateCcw, Truck } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import type {
  Message,
  MessageAccountStatus,
  MessageThreadSummary,
} from "../../shared/types/contracts";
import { useMoney } from "../sms/use-sms";
import { ProviderLink } from "../planning/editor-controls";
import { can, canReprocess } from "./accounts";
import { EmailText, MailboxActions } from "./email-message";
import { MessageEffect } from "./message-effect";
import { MessageOutcomes } from "./message-outcomes";
import { kindText, reasonText, stateOf } from "./message-text";

// Who wrote to whom. A text goes through the service number, and the notice about what somebody wrote is a message of its
// own. An email goes from one address to others, which its card names.
function route({ direction, leg, channel, participant }: Message, person: string) {
  const other = leg === "participant" ? participant || person : "your phone";
  if (channel === "email")
    return leg === "owner"
      ? direction === "in"
        ? "From you to DayByDay"
        : "From DayByDay to you"
      : direction === "in"
        ? `From ${other}`
        : "From you";
  return direction === "in"
    ? `From ${other} to the service number`
    : `From the service number to ${other}`;
}

// One message with everything that is known about it: what it says, what came of it, and how far it got.
export function MessageItem({
  message,
  thread,
  account,
  person,
  open,
}: {
  message: Message;
  thread: MessageThreadSummary;
  account?: MessageAccountStatus;
  person: string;
  // Opens a dialog about this message.
  open: (step: "draft" | "delivery" | "reply" | "forward" | "reprocess") => void;
}) {
  const { stamp } = useLocale();
  const money = useMoney();
  const { channel, email } = message;
  const state = stateOf(message.state, channel);
  const draft = message.state === "draft";
  const arrived = message.direction === "in";
  const segments = Number(message.segments);
  const answerable = !!email && !draft && message.leg === "participant";
  return (
    <li className="message-card" data-direction={message.direction} data-leg={message.leg}>
      <div className="between">
        <small>{draft ? `Draft for ${person}` : route(message, person)}</small>
        <span className={("badge " + state.tone).trim()} title={state.detail}>
          {state.label}
        </span>
      </div>
      {email ? (
        <EmailText message={message} email={email} />
      ) : (
        <p className="message-text">{message.text || "No words yet"}</p>
      )}
      {message.reason && (
        <p className="message-reason">{reasonText(message.reason, channel, arrived)}</p>
      )}
      {message.effect && <MessageEffect message={message} effect={message.effect} />}
      <div className="meta">
        <span>{kindText(message.kind)}</span>
        <time dateTime={message.createdUtc}>{stamp(message.createdUtc)}</time>
        {message.deliveredUtc && <span>Delivered {stamp(message.deliveredUtc)}</span>}
        {segments > 0 && (
          <span>
            {segments} {segments === 1 ? "segment" : "segments"} ·{" "}
            {message.priceMicros == null ? "about " : ""}
            {money(message.priceMicros ?? message.estimateMicros, message.currency)}
          </span>
        )}
        {message.source === "mcp" && <span>By {message.agent || "an assistant"}</span>}
        {message.source === "mailbox" && !arrived && <span>Written outside DayByDay</span>}
        {arrived && message.agent && <span>Understood by {message.agent}</span>}
      </div>
      <MessageOutcomes message={message} thread={thread} />
      <div className="actions">
        {arrived && account && canReprocess(account) && (
          <button onClick={() => open("reprocess")}>
            <RotateCcw aria-hidden />
            Reprocess
          </button>
        )}
        {draft && (
          <button onClick={() => open("draft")}>
            <PencilLine aria-hidden />
            Review draft
          </button>
        )}
        {answerable && can(account, "reply") && (
          <button onClick={() => open("reply")}>
            <Reply aria-hidden />
            Reply
          </button>
        )}
        {answerable && can(account, "forward") && (
          <button onClick={() => open("forward")}>
            <Forward aria-hidden />
            Forward
          </button>
        )}
        {!arrived && !draft && message.source !== "mailbox" && (
          <button onClick={() => open("delivery")}>
            <Truck aria-hidden />
            Delivery
          </button>
        )}
        {email && !can(account, "organize") && !can(account, "trash") && (
          <ProviderLink href={email.link} />
        )}
      </div>
      {email && account && <MailboxActions message={message} email={email} account={account} />}
    </li>
  );
}
