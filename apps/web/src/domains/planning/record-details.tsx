import { Activity as PreservedView, Fragment, useEffect, useState, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { CalendarDays, ChevronRight, History, ListChecks, RefreshCw, Repeat2 } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import { ApiFailure, message } from "../../platform/api";
import { routeHash, useRoute } from "../../shared/lib/route";
import { dayOf, when, shift } from "../../shared/lib/time";
import type { Entry, Item, CalendarEvent } from "../../shared/types/contracts";
import { Skeleton } from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { LinkedText } from "../../shared/ui/linked-text";
import { RecordActivity } from "../activity/activity";
import { isOverdue } from "./items";
import { Editor } from "./editor";
import { ProviderLink } from "./editor-controls";
import { useTasks } from "./google-tasks";
import { useTaskRepeat } from "./task-schedules";
import { RecordActions } from "./record-actions";
import { ActionIcon } from "../../shared/ui/action-icon";
import { recordDestination, type RecordRoute } from "./record-route";
import type { PlanningProps } from "./rows";

type Props = PlanningProps & { route: RecordRoute };

// The workspace already loads all ordinary tasks. Aliases and accounts above the
// list limit need an exact read. An event may be well outside the visible month.
function useRecord({ route: { ref }, items }: Props) {
  const { api, session } = useSession();
  const tasks = useTasks();
  const direct =
    ref.kind === "event" ||
    ref.listId === "@default" ||
    (tasks.error instanceof ApiFailure && tasks.error.code === "google_tasks_limit");
  const query = useQuery({
    queryKey: ref.kind === "event" ? ["google-event", ref.id] : ["google-task", ref.listId, ref.id],
    queryFn: async ({ signal }): Promise<Entry> => {
      if (ref.kind === "event") {
        const event = await api.event(ref.id, signal);
        if (event.id !== ref.id) throw new ApiFailure(404);
        return { ...event, kind: "event" };
      }
      const task = await api.task(ref.listId, ref.id, signal);
      if (task.listId !== ref.listId || task.id !== ref.id) throw new ApiFailure(404);
      return {
        ...task,
        kind: "task",
        listName: ref.listId === "@default" ? "Default list" : "Google Tasks",
      };
    },
    enabled: direct && session.connected,
    staleTime: 15000,
    refetchInterval: 60000,
    retry: false,
  });
  const read = direct ? query : tasks;
  const disconnected = !session.connected || (!direct && tasks.isSuccess && !tasks.data.connected);
  const item = direct
    ? query.data
    : ref.kind === "task"
      ? items.find((t) => t.id === ref.id && t.listId === ref.listId)
      : undefined;
  return {
    item: disconnected || read.isError ? undefined : item,
    disconnected,
    direct,
    pending: !disconnected && read.isPending,
    fetching: read.isFetching,
    error: read.error,
    retry: () => void read.refetch(),
  };
}

function Fact({ name, children }: { name: string; children: ReactNode }) {
  return (
    <div>
      <dt>{name}</dt>
      <dd>{children}</dd>
    </div>
  );
}

function Day({ value }: { value: string }) {
  const { date } = useLocale();
  return (
    <time dateTime={value}>
      {date(value)}, {value.slice(0, 4)}
    </time>
  );
}

function TaskFacts({ item, items }: { item: Item; items: Item[] }) {
  const { stamp } = useLocale();
  const { page, path } = useRoute();
  const siblings = items.filter((t) => t.listId === item.listId);
  const parent = item.parentId && siblings.find((t) => t.id === item.parentId);
  const children = siblings.filter((t) => t.parentId === item.id);
  return (
    <>
      <dl className="data record-fields">
        <Fact name="List">{item.listName || "Google Tasks"}</Fact>
        <Fact name="Scheduled date">
          {item.dueDate ? <Day value={item.dueDate} /> : "Unscheduled"}
        </Fact>
        <Fact name="Deadline">{item.deadline ? <Day value={item.deadline} /> : "None"}</Fact>
        {item.updatedUtc && <Fact name="Last updated">{stamp(item.updatedUtc)}</Fact>}
        {item.completedUtc && <Fact name="Completed">{stamp(item.completedUtc)}</Fact>}
      </dl>
      {item.description && <Description text={item.description} />}
      {parent && (
        <div>
          <h3>Parent task</h3>
          <RouteLink className="record-link" {...recordDestination(page, path, parent)}>
            {parent.title || "Untitled task"} <ChevronRight aria-hidden />
          </RouteLink>
        </div>
      )}
      {!!children.length && (
        <div>
          <h3>Subtasks · {children.length}</h3>
          <ul className="record-children">
            {children.map((t) => (
              <li key={t.id}>
                <RouteLink className="record-link" {...recordDestination(page, path, t)}>
                  {t.title || "Untitled task"} <ChevronRight aria-hidden />
                </RouteLink>
                <span className={t.completed ? "badge green" : "badge"}>
                  {t.completed ? "Completed" : "Open"}
                </span>
              </li>
            ))}
          </ul>
        </div>
      )}
      {!!item.links?.length && (
        <div className="actions">
          {item.links.map((link, index) => (
            <ProviderLink key={index} href={link.url} resource>
              {link.description || link.type || "Resource"}
            </ProviderLink>
          ))}
        </div>
      )}
    </>
  );
}

function Description({ text }: { text: string }) {
  return (
    <div>
      <h3>Description</h3>
      <p className="summary">
        <LinkedText text={text} />
      </p>
    </div>
  );
}

function EventFacts({ item }: { item: CalendarEvent }) {
  const { zone, time } = useLocale();
  const day = when(item, zone);
  const end = item.endDate && shift(item.endDate, -1);
  const reminderText =
    item.reminderMode === "custom"
      ? item.reminders
          .map(
            ({ minutes, method }) =>
              (method === "email" ? "Email" : "Notification") +
              (Number(minutes) === 0 ? " at start" : " · " + minutes + " min before"),
          )
          .join(", ")
      : item.reminderMode === "none"
        ? "None"
        : "Calendar default";
  return (
    <>
      <dl className="data record-fields">
        {item.startUtc && item.endUtc ? (
          <>
            <Fact name="Starts">
              <Day value={dayOf(item.startUtc, zone)} />
              <br />
              <time dateTime={item.startUtc}>{time(item.startUtc)}</time>
            </Fact>
            <Fact name="Ends">
              <Day value={dayOf(item.endUtc, zone)} />
              <br />
              <time dateTime={item.endUtc}>{time(item.endUtc)}</time>
            </Fact>
            <Fact name="Time zone">
              {zone.split("/").map((part, i) => (
                <Fragment key={i}>
                  {i > 0 && (
                    <>
                      /<wbr />
                    </>
                  )}
                  {part}
                </Fragment>
              ))}
            </Fact>
          </>
        ) : (
          day && (
            <Fact name="All day">
              <Day value={day} />
              {end && day !== end && (
                <>
                  {" "}
                  – <Day value={end} />
                </>
              )}
            </Fact>
          )
        )}
        {item.location && <Fact name="Location">{item.location}</Fact>}
        {Number(item.attendeeCount) > 0 && <Fact name="Guests">{item.attendeeCount}</Fact>}
        <Fact name="Availability">{item.transparency === "transparent" ? "Free" : "Busy"}</Fact>
        <Fact name="Visibility">
          {!item.visibility || item.visibility === "default"
            ? "Calendar default"
            : item.visibility[0]?.toUpperCase() + item.visibility.slice(1)}
        </Fact>
        <Fact name="Reminders">{reminderText}</Fact>
      </dl>
      {item.description && <Description text={item.description} />}
      <div className="actions">
        <ProviderLink href={item.meetingLink}>Join Google Meet</ProviderLink>
        {day && (
          <RouteLink className="record-link" page="calendar" path={["day", day]}>
            <CalendarDays aria-hidden />
            View day
          </RouteLink>
        )}
        {day && item.seriesId && (
          <RouteLink
            className="record-link"
            page="calendar"
            path={["list", day, "series", item.seriesId]}
          >
            <Repeat2 aria-hidden />
            View series
          </RouteLink>
        )}
      </div>
    </>
  );
}

function Repeat({ item, items }: { item: Item; items: Item[] }) {
  const repeat = useTaskRepeat(item, items);
  if (!repeat) return null;
  const { recurrence, nextDate } = repeat.occurrence;
  return (
    <p className="series-hint">
      <Repeat2 aria-hidden />
      {recurrence}
      {nextDate && (
        <>
          {" "}
          · Next date <time dateTime={nextDate}>{nextDate}</time>
        </>
      )}
    </p>
  );
}

function RecordBody({
  item,
  items,
  today,
  fetching,
  direct,
}: {
  item: Entry;
  items: Item[];
  today: string;
  fetching: boolean;
  direct: boolean;
}) {
  const task = item.kind === "task";
  const Icon = task ? ListChecks : CalendarDays;
  const recurring = !task && item.recurring;
  const overdue = task && isOverdue(item, today);
  return (
    <>
      <div className="record-heading">
        <span className="icon-block">
          <Icon aria-hidden />
        </span>
        <div>
          <div className="actions">
            <span className={item.completed ? "badge green" : overdue ? "badge red" : "badge blue"}>
              {item.completed ? "Completed" : overdue ? "Overdue" : "Open"}
            </span>
            {recurring && <span className="badge">Recurring</span>}
            {item.readOnly && <span className="badge">Read-only</span>}
          </div>
          <h2>{item.title || "Untitled " + item.kind}</h2>
        </div>
      </div>
      <RecordActions item={item} today={today} details fetching={fetching} direct={direct}>
        <ActionIcon
          label="Activity"
          hint="Jump to activity for this item"
          className="history-jump"
          onClick={() => {
            const panel = document.querySelector<HTMLElement>(".record-history");
            panel?.focus({ preventScroll: true });
            panel?.scrollIntoView({ block: "start" });
          }}
        >
          <History aria-hidden />
        </ActionIcon>
      </RecordActions>
      {task ? <TaskFacts item={item} items={items} /> : <EventFacts item={item} />}
      {task && !direct && <Repeat item={item} items={items} />}
      <ProviderLink href={item.webLink}>
        {task ? "Open Google Tasks" : "Open Google Calendar"}
      </ProviderLink>
    </>
  );
}

// Keep unsaved edits pinned to the version the owner opened during background refreshes.
function RecordEditor({
  item,
  pending,
  unavailable,
  ...props
}: Omit<React.ComponentProps<typeof Editor>, "item"> & {
  item?: Entry;
  pending: boolean;
  unavailable: () => void;
}) {
  const [initial, setInitial] = useState(item);
  useEffect(() => {
    if (!initial && !pending && !item) unavailable();
  }, [initial, pending, item, unavailable]);
  if (!initial && item) setInitial(item);
  if (!initial) return <Skeleton label="Loading editor…" />;
  return <Editor item={initial} {...props} />;
}

export default function RecordDetails(props: Props) {
  const { route, connect, items, today, lists, open } = props;
  const { hash, page, navigate, returnTo } = useRoute();
  const { item, disconnected, pending, fetching, error, retry, direct } = useRecord(props);
  const kind = route.ref.kind;
  const editing = route.tail[0] === "edit";
  const directTask = direct && item?.kind === "task" ? item : null;
  function closeEditor() {
    // A direct edit and an edit reached via details have different return paths.
    // Only skip a confirmation entry when both links are ours and still match.
    if (hash !== location.hash) return;
    const state = history.state;
    const confirming =
      route.tail[1] === "delete" && state?.parent === routeHash(page, [...route.root, "edit"]);
    const parent = confirming ? state.grandparent : state?.parent;
    const destination = parent === routeHash(page, route.root) ? route.root : route.base;
    if (confirming && parent === routeHash(page, destination)) history.go(-2);
    else returnTo(destination, true);
  }
  return (
    <>
      <PreservedView mode={editing ? "hidden" : "visible"}>
        <div className="record-layout">
          <article className="panel stack record-overview">
            {pending ? (
              <Skeleton label={"Loading " + kind + "…"} />
            ) : item ? (
              <RecordBody
                item={item}
                items={items}
                today={today}
                fetching={fetching}
                direct={direct}
              />
            ) : (
              <>
                <h2>{kind === "task" ? "Task" : "Event"} unavailable</h2>
                <p role="status">
                  {disconnected
                    ? "Connect Google to see the current " + kind + "."
                    : error
                      ? message(error)
                      : "This " + kind + " is no longer in your Google account."}{" "}
                  You can still review local activity.
                </p>
                <div className="actions">
                  {disconnected && <button onClick={connect}>Open Google settings</button>}
                  {!disconnected && (
                    <button onClick={retry} disabled={fetching}>
                      <RefreshCw aria-hidden />
                      Retry
                    </button>
                  )}
                </div>
              </>
            )}
          </article>
          <RecordActivity target={route.target} root={route.root} tail={route.tail} />
        </div>
      </PreservedView>
      {editing && (
        <RecordEditor
          item={item?.readOnly || !item?.etag ? undefined : item}
          pending={pending}
          unavailable={() => navigate(route.root, true)}
          today={today}
          items={directTask ? [directTask] : items}
          lists={directTask ? [{ id: directTask.listId, title: directTask.listName }] : lists}
          open={(next) => (next ? open(next) : closeEditor())}
        />
      )}
    </>
  );
}
