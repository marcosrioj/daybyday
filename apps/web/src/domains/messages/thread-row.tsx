import { Mail, CalendarDays, ListChecks, NotebookPen, Smartphone, UserRound } from "lucide-react";
import { useId, type ReactNode } from "react";
import { useLocale } from "../../providers/preferences";
import { useRoute } from "../../shared/lib/route";
import type { MessageLink, MessageThreadSummary } from "../../shared/types/contracts";
import { RouteLink } from "../../shared/ui/route-link";
import { itemRef, recordDestination } from "../planning/record-route";
import { useAccountName } from "./accounts";
import { stateOf } from "./message-text";
import { threadPath } from "./use-messages";

// A task or an event as a conversation shows it. Only the one with which the conversation began can be a deleted one.
export type About = MessageLink & { itemRemoved?: boolean };

// The task or event with which a conversation began. One that began with a text about neither has none.
export const firstOf = (thread: MessageThreadSummary): About | undefined => {
  const { itemKind, itemId, title, itemRemoved, startUtc, date } = thread;
  if (thread.channel === "email")
    return thread.links.find((link) => link.itemKind === itemKind && link.itemId === itemId);
  return itemKind && itemId
    ? { itemKind, itemId, title: title ?? "", itemRemoved, startUtc, date }
    : undefined;
};
// Everything that a conversation is about: the task or event with which it began, and then what was linked to it.
export const itemsOf = (thread: MessageThreadSummary): About[] => {
  const first = firstOf(thread);
  return first && thread.channel !== "email" ? [first, ...thread.links] : thread.links;
};
export const itemKey = ({ itemKind, itemId }: Pick<About, "itemKind" | "itemId">) =>
  itemKind + ":" + itemId;
export const itemTitle = ({ itemKind, title }: Pick<About, "itemKind" | "title">) =>
  title || (itemKind === "task" ? "Untitled task" : "Untitled event");
// The user's own phone has the reminders of each task and event, and one conversation for everything else that they text.
// The reminders that a mailbox sends to itself are among its other mail.
export const personOf = ({ channel, people, kind, itemKind, participant }: MessageThreadSummary) =>
  channel === "email"
    ? kind === "guest"
      ? people.map(({ name }) => name).join(", ") || participant || "Nobody yet"
      : "Your mailbox"
    : kind === "guest"
      ? participant || "Removed person"
      : itemKind
        ? "Your phone"
        : "Your notes";

// What stands for a conversation. An email has a subject, and a text has the person.
export const threadName = (thread: MessageThreadSummary) =>
  thread.channel === "email" ? thread.title || "No subject" : personOf(thread);

export function ItemIcon({ kind }: { kind: string }) {
  return kind === "task" ? <ListChecks aria-hidden /> : <CalendarDays aria-hidden />;
}

// The day, and with enough room also the time.
export function ItemTime({ item, short = false }: { item: About; short?: boolean }) {
  const { intl, date } = useLocale();
  if (item.startUtc) {
    const time = short ? {} : ({ hour: "numeric", minute: "2-digit" } as const);
    return (
      <time dateTime={item.startUtc}>
        {intl.formatDate(item.startUtc, { month: "short", day: "numeric", ...time })}
      </time>
    );
  }
  return item.date ? <time dateTime={item.date}>{date(item.date)}</time> : null;
}

// Nobody knows the title of something that was deleted, unless a message told it.
export function ItemChip({ item, short = false }: { item: About; short?: boolean }) {
  const { page, path } = useRoute();
  const { itemKind, itemId, itemRemoved, title } = item;
  const named = !itemRemoved || !!title;
  const name = named ? itemTitle(item) : itemKind === "task" ? "Deleted task" : "Deleted event";
  const words = (
    <>
      <ItemIcon kind={itemKind} />
      <span className="sr-only">{itemKind === "task" ? "Task:" : "Event:"}</span>
      <span className="message-chip-title">{name}</span>
      {itemRemoved ? named && <small>Deleted</small> : <ItemTime item={item} short={short} />}
    </>
  );
  return itemRemoved ? (
    <span className="message-chip" data-removed>
      {words}
    </span>
  ) : (
    <RouteLink
      {...recordDestination(page, path, itemRef(itemKind, itemId))}
      className="message-chip"
      data-kind={itemKind}
      title={name}
    >
      {words}
    </RouteLink>
  );
}

const most = 3;

// The tasks and events of a conversation, each a link to its record: tasks green and events blue, as in the rest of the
// app, and always with their icon and their kind in words. A list shows the first few with their day. The conversation
// shows all with their time, and what the user can do with them stands at the end.
export function ItemChips({
  items,
  all = false,
  label,
  children,
}: {
  items: About[];
  all?: boolean;
  label?: string;
  children?: ReactNode;
}) {
  const id = useId();
  // One more takes no more room than the words that would stand for it.
  const shown = all || items.length <= most + 1 ? items : items.slice(0, most);
  if (!items.length) return children ? <div className="message-about">{children}</div> : null;
  return (
    <div className="message-about">
      {label && <span id={id}>{label}</span>}
      <ul
        className="message-chips"
        aria-labelledby={label && id}
        aria-label={label ? undefined : "Tasks and events"}
      >
        {shown.map((item) => (
          <li key={itemKey(item)}>
            <ItemChip item={item} short={!all} />
          </li>
        ))}
        {shown.length < items.length && <li>+{items.length - shown.length} more</li>}
      </ul>
      {children}
    </div>
  );
}

// One conversation in a list. The whole card opens it, and its tasks and events are links of their own. On the page of a
// task or event only the other ones are named. A confirmation is about the first one, so it is told with its name as soon
// as somebody could think of another.
export function ThreadRow({ thread, here }: { thread: MessageThreadSummary; here?: string }) {
  const { stamp } = useLocale();
  const nameOf = useAccountName();
  const email = thread.channel === "email";
  const Icon = email
    ? Mail
    : thread.kind === "guest"
      ? UserRound
      : thread.itemKind
        ? Smartphone
        : NotebookPen;
  const first = firstOf(thread);
  const unread = Number(thread.unread);
  const state = thread.lastState ? stateOf(thread.lastState, thread.channel) : undefined;
  const others = itemsOf(thread).filter((item) => itemKey(item) !== here);
  return (
    <li className="message-row" data-unread={unread > 0 || undefined}>
      <RouteLink page="messages" path={threadPath(thread.id)} className="message-row-link">
        <span className="icon-block">
          <Icon aria-hidden />
        </span>
        <span className="message-row-text">
          <strong>{threadName(thread)}</strong>
          {email && <span className="message-people">{personOf(thread)}</span>}
          <span className="message-last">
            {thread.lastText || (email ? "Its text is not saved here" : "No messages")}
          </span>
          <span className="meta">
            <time dateTime={thread.lastUtc}>{stamp(thread.lastUtc)}</time>
            <span>{thread.account ? nameOf(thread.account) : "SMS · disconnected"}</span>
            {thread.confirmedUtc && (
              <span>Confirmed{first && thread.links.length > 0 && ` · ${itemTitle(first)}`}</span>
            )}
            {thread.state === "closed" && <span>Closed</span>}
          </span>
        </span>
        <span className="message-row-state">
          {unread > 0 && <span className="badge blue">{unread} new</span>}
          {thread.needsReview && <span className="badge amber">Needs review</span>}
          {state && (
            <span className={("badge " + state.tone).trim()} title={state.detail}>
              {state.label}
            </span>
          )}
        </span>
      </RouteLink>
      <ItemChips items={others} label={here && "Also about"} />
    </li>
  );
}
