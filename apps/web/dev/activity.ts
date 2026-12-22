import type {
  Activity,
  ActivityAppend,
  CalendarRecord,
  TaskRecord,
} from "../src/shared/types/contracts";

type RecordItem = TaskRecord | CalendarRecord;
type Fields = Record<string, string | null>;

const createdRecord = { field: "Record", before: null, after: "Created" };
const creationOutcomes: Record<string, string> = {
  task_create: "Google task created.",
  event_create: "Google event created.",
  question_create: "Question created.",
};

// Mirror only the fields the demo can display. Never log etags or an entire request.
function fields(item?: RecordItem): Fields {
  if (!item) return {};
  const common = {
    Title: item.title || null,
    Description: item.description || null,
    Status: item.completed ? "Completed" : "Open",
  };
  if ("listId" in item) {
    return {
      ...common,
      "Scheduled date": item.dueDate,
      Deadline: item.deadline,
      "Parent task": item.parentId,
    };
  }
  return {
    ...common,
    "Start date": item.dueDate,
    "End date (exclusive)": item.endDate,
    "Start time": item.startUtc,
    "End time": item.endUtc,
    "Time zone": item.zone,
    Location: item.location || null,
    Visibility: item.visibility,
    Availability: item.transparency === "transparent" ? "Free" : "Busy",
    Colour: item.colorId,
    Reminders:
      item.reminderMode === "custom"
        ? item.reminders.map(({ method, minutes }) => `${method} ${minutes} min before`).join(", ")
        : item.reminderMode,
  };
}

export function demoActivity(today: string, withPlanner = false) {
  function sample(
    action: string,
    time: string,
    detail: string,
    outcome: string,
    status = "succeeded",
    changes: Activity["changes"] = null,
    target = "",
  ): Activity {
    const timestamp = today + "T" + time + ":00Z";
    return {
      // Each sample has a unique time, so links survive a demo reload.
      id: "00000000-0000-4000-8000-00000000" + time.replace(":", ""),
      interactionId: null,
      action,
      source: "mcp",
      agent: "Claude",
      target,
      detail,
      outcome,
      status,
      hasChanges: !!changes?.length,
      changes,
      startedUtc: timestamp,
      finishedUtc: status === "started" ? null : timestamp,
    };
  }
  const entries: Activity[] = [
    sample(
      "event_update",
      "19:45",
      "Move the workshop to Friday morning.",
      "Event updated.",
      "succeeded",
      [
        { field: "Start", before: "Thursday at 2 p.m.", after: "Friday at 10 a.m." },
        { field: "Location", before: "Studio 2", after: "Studio 4" },
        {
          field: "Description",
          before: "Workshop agenda\nSketch in pencil\nReview the results",
          after: "Workshop agenda\nSketch in charcoal\nReview the results",
        },
      ],
      "primary event=brief",
    ),
    sample(
      "task_create",
      "19:38",
      "Prepare the workshop materials.",
      "Task created.",
      "succeeded",
      [createdRecord],
      "list=demo task=supplies",
    ),
    sample(
      "event_create",
      "18:10",
      "Schedule a rehearsal for the book club.",
      "The calendar was unavailable.",
      "failed",
    ),
    sample("tasks_list", "17:05", "", "Read 8 tasks."),
    sample(
      "task_completion",
      "16:35",
      "Mark the reading list as complete.",
      "Task completed.",
      "succeeded",
      [{ field: "Status", before: "Open", after: "Completed" }],
      "list=demo task=tickets",
    ),
    sample(
      "task_delete",
      "16:00",
      "Remove the duplicate reminder.",
      "Task deleted.",
      "succeeded",
      [
        { field: "Title", before: "Pick up the library books", after: null },
        { field: "Scheduled date", before: today, after: null },
      ],
      "list=demo task=removed",
    ),
  ];
  if (withPlanner) {
    entries.unshift(
      sample(
        "task_update",
        "19:52",
        "Add a deadline for the supply run.",
        "Task updated.",
        "succeeded",
        [{ field: "Deadline", before: null, after: today }],
        "list=demo task=supplies",
      ),
    );
    entries.push(
      sample(
        "event_create",
        "15:45",
        "Schedule the weekly studio review.",
        "Event created.",
        "succeeded",
        [createdRecord],
        "primary event=brief",
      ),
    );
  }

  function record(action: string, previous?: RecordItem, next?: RecordItem) {
    const item = next ?? previous;
    if (!item) return;
    const target =
      "listId" in item ? `list=${item.listId} task=${item.id}` : `primary event=${item.id}`;
    recordChange(action, target, fields(previous), fields(next));
  }

  function recordChange(action: string, target: string, old: Fields = {}, current: Fields = {}) {
    const changes = Object.keys(old)
      .map((field) => ({ field, before: old[field] ?? null, after: current[field] ?? null }))
      .filter(({ before, after }) => before !== after);
    // A creation says only that the record is new.
    if (!changes.length && creationOutcomes[action]) changes.push(createdRecord);
    if (!changes.length) return;
    const stamp = new Date().toISOString();
    entries.unshift({
      id: crypto.randomUUID(),
      interactionId: null,
      action,
      source: "web",
      target,
      detail: "",
      status: "succeeded",
      outcome:
        creationOutcomes[action] ??
        (changes.length === 1 ? "1 field changed." : changes.length + " fields changed."),
      hasChanges: true,
      changes,
      startedUtc: stamp,
      finishedUtc: stamp,
    });
  }

  async function handle(request: Request) {
    if (request.method === "POST") {
      const { interactionId, detail } = (await request.json()) as ActivityAppend;
      if (!entries.some((entry) => entry.id === interactionId && !entry.interactionId))
        return Response.json({}, { status: 404 });
      if (!detail.trim() || detail.length > 2000)
        return Response.json({ errorCode: "invalid_detail" }, { status: 422 });
      const stamp = new Date().toISOString();
      const id = crypto.randomUUID();
      entries.unshift({
        id,
        interactionId,
        action: "activity_append",
        source: "web",
        status: "succeeded",
        hasChanges: false,
        target: interactionId,
        detail: detail.trim(),
        outcome: "Detail added.",
        startedUtc: stamp,
        finishedUtc: stamp,
      });
      return Response.json(id);
    }
    const params = new URL(request.url).searchParams;
    const offset = Number(params.get("offset") || 0);
    const limit = Number(params.get("limit") || 50);
    const root = params.get("interactionId");
    const target = request.headers.get("DayByDay-Target");
    if (target !== null && (!target || target.length > 2048))
      return Response.json({ errorCode: "invalid_activity_filter" }, { status: 422 });
    // As on the server, a task is found by its ID, because its list is only where it was at the time.
    const ending = target?.match(/^list=.+( task=.+)$/)?.[1];
    const interactions =
      target === null
        ? null
        : new Set(
            entries
              .filter(
                (entry) =>
                  entry.target === target ||
                  (ending && entry.target.endsWith(ending) && entry.hasChanges),
              )
              .map((entry) => entry.id),
          );
    const search = request.headers.get("DayByDay-Search")?.trim().toLowerCase() ?? "";
    if (search.length > 100)
      return Response.json({ errorCode: "invalid_activity_filter" }, { status: 422 });
    const filtered = entries.filter((entry) => {
      if (
        search &&
        ![
          entry.action,
          entry.detail,
          entry.outcome,
          entry.target,
          entry.id,
          entry.interactionId,
        ].some((value) => value?.toLowerCase().includes(search))
      )
        return false;
      if (interactions && !interactions.has(entry.interactionId ?? entry.id)) return false;
      if (root && entry.id !== root && entry.interactionId !== root) return false;
      if (params.get("changesOnly") === "true" && !entry.hasChanges) return false;
      return (["source", "action", "status"] as const).every(
        (key) => !params.has(key) || params.get(key) === entry[key],
      );
    });
    const items = filtered.slice(offset, offset + limit);
    return Response.json({
      items: root ? items : items.map((entry) => ({ ...entry, changes: null })),
      hasMore: offset + items.length < filtered.length,
      total: filtered.length,
    });
  }
  return Object.assign(handle, { record, recordChange });
}
