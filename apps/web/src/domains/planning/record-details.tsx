import {
  Activity as PreservedView,
  Fragment,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { useQuery } from "@tanstack/react-query";
import {
  CalendarDays,
  ChevronRight,
  CornerLeftUp,
  ListChecks,
  ListTree,
  RefreshCw,
  Repeat2,
} from "lucide-react";
import { useLocale } from "../../providers/preferences";
import { useSession } from "../../providers/session";
import { ApiFailure, message } from "../../platform/api";
import { useCloseEditor, useRoute } from "../../shared/lib/route";
import { dayOf, when, shift } from "../../shared/lib/time";
import type { Entry, Item, CalendarEvent } from "../../shared/types/contracts";
import { Skeleton } from "../../shared/ui/controls";
import { RouteLink } from "../../shared/ui/route-link";
import { SectionTitle } from "../../shared/ui/section-title";
import { ActivityJump, RecordActivity } from "../activity/activity";
import { RecordMessages } from "../messages/record-messages";
import { isOverdue, taskItems } from "./items";
import { Editor } from "./editor";
import { ProviderLink } from "./editor-controls";
import { useTasks } from "./tasks";
import { describeRepeat } from "./task-repeat";
import { RecordActions } from "./record-actions";
import { Attachments, Checklist, History, SyncBadge, priorityName } from "./record-extras";
import { useDescription } from "./description";
import { recordDestination, type RecordRoute } from "./record-route";
import type { PlanningProps } from "./rows";

type Props = Pick<PlanningProps, "today" | "open"> & { route: RecordRoute };

// The workspace already loads all ordinary tasks. A task that is not among them, such as one that an assistant added a
// moment ago, needs its own read, and an event may be well outside the visible month. The list in the address is only
// where a task was when the link was made, so its ID alone finds it.
function useRecord({ route: { ref } }: Props) {
  const { api } = useSession();
  const tasks = useTasks();
  // The workspace can still be rendering the previous page when this observer
  // resolves. Read the revision, siblings and loading state from one snapshot.
  const page = ref.kind === "task" && tasks.isSuccess ? tasks.data : undefined;
  const items = useMemo(() => (page ? taskItems(page) : []), [page]);
  const selected = (rows: Item[]) => rows.find((task) => task.id === ref.id);
  const loaded = selected(items);
  const direct = ref.kind === "event" || (!tasks.isPending && !loaded);
  const query = useQuery({
    queryKey: [ref.kind, ref.id],
    queryFn: async ({ signal }): Promise<Entry> => {
      if (ref.kind === "event") {
        const event = await api.event(ref.id, signal);
        if (event.id !== ref.id) throw new ApiFailure(404);
        return { ...event, kind: "event" };
      }
      const task = await api.task(ref.id, signal);
      if (task.id !== ref.id) throw new ApiFailure(404);
      const list = page?.lists.find(({ id }) => id === task.listId);
      return { ...task, kind: "task", listName: list?.title ?? "Tasks" };
    },
    enabled: direct,
    staleTime: 15000,
    refetchInterval: 60000,
    retry: false,
  });
  const read = direct ? query : tasks;
  const item = direct ? query.data : loaded;
  return {
    item: read.isError ? undefined : item,
    items,
    lists: page?.lists ?? [],
    direct,
    pending: read.isPending,
    fetching: read.isFetching,
    error: read.error,
    retry: () => void read.refetch(),
    async refresh(again = false): Promise<Entry | undefined> {
      const latest = await read.refetch({ cancelRefetch: again });
      if (!latest.isSuccess) return;
      if ("kind" in latest.data) return latest.data;
      return selected(taskItems(latest.data));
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
        <div className="stack">
          <SectionTitle icon={CornerLeftUp} tone="green" title="Parent task" />
          <RouteLink className="record-link" {...recordDestination(page, path, parent)}>
            {parent.title || "Untitled task"} <ChevronRight aria-hidden />
          </RouteLink>
        </div>
      )}
      {!!children.length && (
        <div className="stack">
          <SectionTitle icon={ListTree} tone="green" title="Subtasks" count={children.length} />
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
        <ProviderLink href={item.meetingLink} resource>
          Join the meeting
        </ProviderLink>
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
  refresh: (again?: boolean) => Promise<Entry | undefined>;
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
      <RecordMessages record={item} />
      {item.id && <Attachments item={item} />}
      {item.id && <History item={item} />}
      <ProviderLink href={item.webLink} />
    </>
  );
}

// Keep unsaved edits pinned to the version that was opened during background refreshes.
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
  const { route, today, open } = props;
  const { navigate } = useRoute();
  const closeEditor = useCloseEditor(route);
  const { item, items, lists, pending, fetching, error, retry, direct, refresh } = useRecord(props);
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
                  {error ? message(error) : "This " + kind + " is no longer available."} You can
                  still review local activity.
                </p>
                <div className="actions">
                  <button onClick={retry} disabled={fetching}>
                    <RefreshCw aria-hidden />
                    Retry
                  </button>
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
