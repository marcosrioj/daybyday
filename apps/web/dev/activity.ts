import type { Activity, ActivityAppend } from "../src/shared/types/contracts";

export function demoActivity(today: string) {
  function sample(
    action: string,
    time: string,
    detail: string,
    outcome: string,
    status = "succeeded",
    changes: Activity["changes"] = null,
  ): Activity {
    const timestamp = today + "T" + time + ":00Z";
    return {
      id: crypto.randomUUID(),
      interactionId: null,
      action,
      source: "mcp",
      target: "",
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
    ),
    sample("task_create", "19:38", "Prepare the workshop materials.", "Task created."),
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
    ),
    sample("task_delete", "16:00", "Remove the duplicate reminder.", "Task deleted.", "succeeded", [
      { field: "Title", before: "Pick up the library books", after: null },
      { field: "Scheduled date", before: today, after: null },
    ]),
  ];
  return async (request: Request) => {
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
    const filtered = entries.filter((entry) => {
      if (root && entry.id !== root && entry.interactionId !== root) return false;
      if (params.get("changesOnly") === "true" && !entry.hasChanges) return false;
      return (["source", "action", "status"] as const).every(
        (key) => !params.has(key) || params.get(key) === entry[key],
      );
    });
    const page = filtered.slice(offset, offset + limit);
    return Response.json(root ? page : page.map((entry) => ({ ...entry, changes: null })));
  };
}
