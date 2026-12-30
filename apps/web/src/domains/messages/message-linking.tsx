import { useId, useRef, useState, type ReactNode } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Temporal } from "@js-temporal/polyfill";
import { message } from "../../platform/api";
import { useLocale } from "../../providers/preferences";
import { useSession, useWrite } from "../../providers/session";
import { useSearchTerm } from "../../shared/lib/search-term";
import { shift } from "../../shared/lib/time";
import type { Schema, MessageRecord, MessageThreadSummary } from "../../shared/types/contracts";
import { Dialog, SearchField, Skeleton } from "../../shared/ui/controls";
import { useCalendar } from "../planning/calendar-data";
import { useTasks } from "../planning/tasks";
import {
  firstOf,
  ItemIcon,
  itemKey,
  itemsOf,
  ItemTime,
  itemTitle,
  threadName,
  type About,
} from "./thread-row";

// Shows a check at once and sends one after another, so that quick checks never cross on their way.
function useLinking() {
  const { api, write, error } = useWrite();
  const waiting = useRef(new Map<string, () => Promise<unknown>>());
  const [chosen, setChosen] = useState<ReadonlyMap<string, boolean>>(new Map());
  const keyOf = (threadId: string, item: About | MessageRecord) => threadId + " " + itemKey(item);
  function link(threadId: string, item: About | MessageRecord, linked: boolean) {
    const key = keyOf(threadId, item);
    setChosen((now) => new Map(now).set(key, linked));
    // The last check of a row counts, and it goes to the end of the line.
    waiting.current.delete(key);
    waiting.current.set(key, () =>
      api.linkMessageThread(threadId, item.itemKind, item.itemId, linked),
    );
    void write(
      async () => {
        try {
          for (const [next, send] of waiting.current) {
            waiting.current.delete(next);
            await send();
          }
        } catch (failure) {
          // What the server has is shown again.
          waiting.current.clear();
          setChosen(new Map());
          throw failure;
        }
      },
      undefined,
      false,
    );
  }
  const linked = (threadId: string, item: About | MessageRecord, saved: boolean) =>
    chosen.get(keyOf(threadId, item)) ?? saved;
  return { link, linked, error };
}

// On a phone the keyboard would hide what is offered, as on the pages that edit a record.
const searchFirst = () => !window.matchMedia("(pointer: coarse)").matches;

function Choice({
  checked,
  change,
  children,
}: {
  checked: boolean;
  // Nothing for a row that stays as it is.
  change?: (checked: boolean) => void;
  children: ReactNode;
}) {
  return (
    <li>
      <label className="check message-choice">
        <input
          type="checkbox"
          checked={checked}
          disabled={!change}
          onChange={(event) => change?.(event.target.checked)}
        />
        {children}
      </label>
    </li>
  );
}

function Choices({ title, children }: { title: string; children: ReactNode[] }) {
  const id = useId();
  return children.length ? (
    <section aria-labelledby={id}>
      <h3 id={id}>{title}</h3>
      <ul className="message-choices">{children}</ul>
    </section>
  ) : null;
}

type Found = Pick<Schema["SearchHitDto"], "id" | "title" | "date">;

// An event with a time has an instant, and everything else has a day or nothing.
const about = (itemKind: string, { id, title, date }: Found): About => {
  const timed = !!date?.includes("T");
  return { itemKind, itemId: id, title, startUtc: timed ? date : null, date: timed ? null : date };
};
const suggested = 5;

// The tasks and events of one conversation. Without words it offers what changed last and what comes next, because a
// message is most often about one of these.
export function LinkItems({ thread, close }: { thread: MessageThreadSummary; close: () => void }) {
  const { api } = useSession();
  const { zone } = useLocale();
  const { link, linked, error } = useLinking();
  const [text, setText] = useState("");
  // What was linked when the dialog opened keeps its place, so that no row moves under a finger.
  const [start] = useState(() => itemsOf(thread).filter(({ itemRemoved }) => !itemRemoved));
  const term = useSearchTerm(text);
  const today = Temporal.Now.plainDateISO(zone).toString();
  const tasks = useTasks();
  const calendar = useCalendar(today, 62);
  const query = useQuery({
    queryKey: ["search", "items", term, zone],
    queryFn: async ({ signal }) => {
      // People also write about an appointment that is over.
      const from = shift(today, -62);
      const [next, past] = await Promise.all([
        api.search(term, zone, signal, { types: ["tasks", "events"] }),
        api.search(term, zone, signal, { types: ["events"], from }),
      ]);
      const events = new Map([...next.events, ...past.events].map((event) => [event.id, event]));
      return {
        tasks: next.tasks.map((task) => about("task", task)),
        events: [...events.values()].map((event) => about("event", event)),
      };
    },
    enabled: !!term,
    placeholderData: keepPreviousData,
    gcTime: 0,
  });
  const saved = new Set(itemsOf(thread).map(itemKey));
  const isNew = (item: About) => !start.some((known) => itemKey(known) === itemKey(item));
  const latest = (tasks.data?.tasks ?? [])
    .filter(({ completed }) => !completed)
    .sort((a, b) => (b.updatedUtc ?? "").localeCompare(a.updatedUtc ?? ""))
    .map(({ id, title, dueDate }) => about("task", { id, title, date: dueDate }))
    .filter(isNew)
    .slice(0, suggested);
  const next = (calendar.data?.events ?? [])
    .map(({ id, title, startUtc, dueDate }) =>
      about("event", { id, title, date: startUtc ?? dueDate }),
    )
    .filter(isNew)
    .slice(0, suggested);
  const offered = new Set([...latest, ...next].map(itemKey));
  // Something that the user found with words is still there when they clear them.
  const added = thread.links.filter((item) => isNew(item) && !offered.has(itemKey(item)));
  const began = firstOf(thread);
  const row = (item: About) => {
    const first = !!began && itemKey(item) === itemKey(began);
    return (
      <Choice
        key={itemKey(item)}
        checked={first || linked(thread.id, item, saved.has(itemKey(item)))}
        change={first ? undefined : (on) => link(thread.id, item, on)}
      >
        <span className="message-kind" data-kind={item.itemKind}>
          <ItemIcon kind={item.itemKind} />
        </span>
        <span>
          <span className="sr-only">{item.itemKind === "task" ? "Task: " : "Event: "}</span>
          <strong>{itemTitle(item)}</strong> <ItemTime item={item} />
          {first && (
            <small>The conversation began with it. A confirmation counts for this one.</small>
          )}
        </span>
      </Choice>
    );
  };
  const found = query.data;
  return (
    <Dialog title="Link tasks and events" close={close}>
      <div className="stack">
        <p>
          This conversation shows on each task and event that you check. Every check is saved at
          once, and nothing is sent.
        </p>
        <SearchField
          focus={searchFirst()}
          label="Search tasks and events"
          placeholder="Search tasks and events…"
          value={text}
          onChange={(value) => setText(value.slice(0, 100))}
        />
        {error && <p role="alert">{error}</p>}
        {!term ? (
          <>
            <Choices title="Linked">{[...start, ...added].map(row)}</Choices>
            <Choices title="Tasks that changed last">{latest.map(row)}</Choices>
            <Choices title="Next events">{next.map(row)}</Choices>
          </>
        ) : query.isError ? (
          <p role="alert">{message(query.error)}</p>
        ) : !found ? (
          <Skeleton label="Searching…" />
        ) : (
          <div className="stack" aria-busy={query.isPlaceholderData}>
            <Choices title="Tasks">{found.tasks.map(row)}</Choices>
            <Choices title="Events">{found.events.map(row)}</Choices>
            {!found.tasks.length && !found.events.length && (
              <p role="status">No task or event matches.</p>
            )}
          </div>
        )}
        <div className="actions">
          <button className="primary" onClick={close}>
            Done
          </button>
        </div>
      </div>
    </Dialog>
  );
}

const newest = 25;

// The same from the other side: the conversations of one task or event, the last changed first.
export function LinkConversations({ item, close }: { item: MessageRecord; close: () => void }) {
  const { api } = useSession();
  const { stamp } = useLocale();
  const { link, linked, error } = useLinking();
  const [text, setText] = useState("");
  const term = useSearchTerm(text);
  const params = { kind: "guest", search: term || undefined, offset: 0, limit: newest } as const;
  const query = useQuery({
    queryKey: ["messages", "threads", params],
    queryFn: ({ signal }) => api.messageThreads(params, signal),
    placeholderData: keepPreviousData,
  });
  const kind = item.itemKind;
  const here = itemKey(item);
  const threads = query.data?.items ?? [];
  return (
    <Dialog title="Link conversations" close={close}>
      <div className="stack">
        <p>
          Each conversation that you check shows on this {kind}. Every check is saved at once, and
          nothing is sent.
        </p>
        <SearchField
          focus={searchFirst()}
          label="Search conversations"
          placeholder="Search names, titles and messages…"
          value={text}
          onChange={(value) => setText(value.slice(0, 100))}
        />
        {error && <p role="alert">{error}</p>}
        {query.isError ? (
          <p role="alert">{message(query.error)}</p>
        ) : query.isPending ? (
          <Skeleton label="Loading conversations…" />
        ) : threads.length ? (
          <div className="stack" aria-busy={query.isPlaceholderData}>
            <Choices title="Conversations">
              {threads.map((thread) => {
                const items = itemsOf(thread);
                const began = firstOf(thread);
                const first = !!began && itemKey(began) === here;
                return (
                  <Choice
                    key={thread.id}
                    checked={
                      first ||
                      linked(
                        thread.id,
                        item,
                        items.some((known) => itemKey(known) === here),
                      )
                    }
                    change={first ? undefined : (on) => link(thread.id, item, on)}
                  >
                    <span>
                      <strong>{threadName(thread)}</strong>{" "}
                      <time dateTime={thread.updatedUtc}>{stamp(thread.updatedUtc)}</time>
                      <span className="message-last">{thread.lastText || "No messages"}</span>
                      <small>
                        {first
                          ? `The conversation began with this ${kind}.`
                          : items.length
                            ? "About " + items.map(itemTitle).join(", ")
                            : "About no task or event yet."}
                        {thread.state === "closed" && " Closed."}
                      </small>
                    </span>
                  </Choice>
                );
              })}
            </Choices>
            {query.data.hasMore && (
              <p className="hint">
                Only the newest {newest} are here. Type a name or a word to find another one.
              </p>
            )}
          </div>
        ) : (
          <p role="status">{term ? "No conversation matches." : "There is no conversation yet."}</p>
        )}
        <div className="actions">
          <button className="primary" onClick={close}>
            Done
          </button>
        </div>
      </div>
    </Dialog>
  );
}
