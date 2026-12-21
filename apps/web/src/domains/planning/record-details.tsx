import {
  Activity as PreservedView,
  Fragment,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { useQuery } from "@tanstack/react-query";
import { CalendarDays, ChevronRight, ListChecks, RefreshCw, Repeat2 } from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import { ApiFailure, message } from "../../platform/api";
import { useCloseEditor, useRoute } from "../../shared/lib/route";
import { dayOf, when, shift } from "../../shared/lib/time";
import type { Entry, Item, CalendarEvent } from "../../shared/types/contracts";
import { Skeleton } from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { ActivityJump, RecordActivity } from "../activity/activity";
import { isOverdue, taskItems } from "./items";
import { Editor } from "./editor";
import { ProviderLink } from "./editor-controls";
import { useTasks } from "./google-tasks";
import { describeRepeat } from "./task-repeat";
import { useTaskRepeat } from "./task-schedules";
import { RecordActions } from "./record-actions";
import { Attachments, Checklist, History, SyncBadge, priorityName } from "./record-extras";
import { useDescription } from "./description";
import { recordDestination, type RecordRoute } from "./record-route";
import type { PlanningProps } from "./rows";

type Props = Pick<PlanningProps, "today" | "connect" | "open"> & { route: RecordRoute };

// The workspace already loads all ordinary tasks. Aliases and accounts above the
// list limit need an exact read. An event may be well outside the visible month.
function useRecord({ route: { ref } }: Props) {
  const { api } = useSession();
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
        listName: ref.listId === "@default" ? "Default list" : "Tasks",
      };
    },
    enabled: direct,
    staleTime: 15000,
    refetchInterval: 60000,
    retry: false,
  });
  const read = direct ? query : tasks;
  const disconnected = !direct && tasks.isSuccess && !tasks.data.connected;
  // The workspace can still be rendering the previous page when this observer
  // resolves. Read the revision, siblings and loading state from one snapshot.
  const page = !direct && tasks.isSuccess && tasks.data.connected ? tasks.data : undefined;
  const items = useMemo(() => (page ? taskItems(page) : []), [page]);
  function selected(rows: Item[]) {
    if (ref.kind === "task") return rows.find((t) => t.id === ref.id && t.listId === ref.listId);
  }
  const item = direct ? query.data : selected(items);
  return {
    item: disconnected || read.isError ? undefined : item,
    items,
    lists: page?.lists ?? [],
    disconnected,
    direct,
    pending: !disconnected && read.isPending,
    fetching: read.isFetching,
    error: read.error,
    retry: () => void read.refetch(),
    async refresh(): Promise<Entry | undefined> {
      const latest = await read.refetch({ cancelRefetch: false });
      if (!latest.isSuccess) return;
      if ("kind" in latest.data) return latest.data;
      if (latest.data.connected) return selected(taskItems(latest.data));
    },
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

function TaskFacts({
  item,
  items,
  description,
}: {
  item: Item;
  items: Item[];
  description: ReactNode;
}) {
  const { stamp } = useLocale();
  const { page, path } = useRoute();
  const siblings = items.filter((t) => t.listId === item.listId);
  const parent = item.parentId && siblings.find((t) => t.id === item.parentId);
  const children = siblings.filter((t) => t.parentId === item.id);
  return (
    <>
      <dl className="data record-fields">
        <Fact name="List">{item.listName || "Tasks"}</Fact>
        {Number(item.priority) > 0 && (
          <Fact name="Priority">{priorityName(Number(item.priority))}</Fact>
        )}
        {!!item.estimateMinutes && <Fact name="Estimate">{item.estimateMinutes} min</Fact>}
        <Fact name="Scheduled date">
          {item.dueDate ? <Day value={item.dueDate} /> : "Unscheduled"}
        </Fact>
        <Fact name="Deadline">{item.deadline ? <Day value={item.deadline} /> : "None"}</Fact>
        {item.recurrence && <Fact name="Repeat">{describeRepeat(item.recurrence)}</Fact>}
        {!!item.reminders?.length && (
          <Fact name="Reminders">
            {item.reminders.map((reminder) => stamp(reminder.atUtc)).join(" · ")}
          </Fact>
        )}
        {item.updatedUtc && <Fact name="Last updated">{stamp(item.updatedUtc)}</Fact>}
        {item.completedUtc && <Fact name="Completed">{stamp(item.completedUtc)}</Fact>}
      </dl>
      {description}
      {!item.parentId && <Checklist taskId={item.id} total={Number(item.itemsTotal)} />}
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

function EventFacts({ item, description }: { item: CalendarEvent; description: ReactNode }) {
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
        {!!item.attendees?.length && (
          <Fact name="Guest list">
            {item.attendees.map((guest) => guest.name || guest.email).join(", ")}
          </Fact>
        )}
        <Fact name="Availability">{item.transparency === "transparent" ? "Free" : "Busy"}</Fact>
        <Fact name="Visibility">
          {!item.visibility || item.visibility === "default"
            ? "Calendar default"
            : item.visibility[0]?.toUpperCase() + item.visibility.slice(1)}
        </Fact>
        <Fact name="Reminders">{reminderText}</Fact>
      </dl>
      {description}
      <div className="actions">
        <ProviderLink href={item.meetingLink}>Join the meeting</ProviderLink>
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
  refresh,
}: {
  item: Entry;
  items: Item[];
  today: string;
  fetching: boolean;
  direct: boolean;
  refresh: () => Promise<Entry | undefined>;
}) {
  const { busy, description } = useDescription(item, fetching, refresh);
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
            <SyncBadge state={String(item.syncState)} />
          </div>
          <h2>{item.title || "Untitled " + item.kind}</h2>
        </div>
      </div>
      <RecordActions item={item} today={today} details fetching={fetching || busy} direct={direct}>
        <ActivityJump />
      </RecordActions>
      {task ? (
        <TaskFacts item={item} items={items} description={description} />
      ) : (
        <EventFacts item={item} description={description} />
      )}
      {task && !direct && <Repeat item={item} items={items} />}
      {item.id && <Attachments item={item} />}
      {item.id && <History item={item} />}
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
  const { route, connect, today, open } = props;
  const { navigate } = useRoute();
  const closeEditor = useCloseEditor(route);
  const { item, items, lists, disconnected, pending, fetching, error, retry, direct, refresh } =
    useRecord(props);
  const kind = route.ref.kind;
  const editing = route.tail[0] === "edit";
  const directTask = direct && item?.kind === "task" ? item : null;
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
                refresh={refresh}
              />
            ) : (
              <>
                <h2>{kind === "task" ? "Task" : "Event"} unavailable</h2>
                <p role="status">
                  {disconnected
                    ? "Connect Google to see the current " + kind + "."
                    : error
                      ? message(error)
                      : "This " + kind + " is no longer available."}{" "}
                  You can still review local activity.
                </p>
                <div className="actions">
                  {disconnected && <button onClick={connect}>Open settings</button>}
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
