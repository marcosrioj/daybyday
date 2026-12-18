import type { Activity, ActivityAppend } from "../src/shared/types/contracts";

export function demoActivity(today: string) {
  function sample(
    action: string,
    time: string,
    detail: string,
    outcome: string,
    status = "succeeded",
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
      startedUtc: timestamp,
      finishedUtc: status === "started" ? null : timestamp,
    };
  }
  const entries: Activity[] = [
    sample("event_update", "19:45", "Move the workshop to Friday morning.", "Event updated."),
    sample("task_create", "19:38", "Prepare the workshop materials.", "Task created."),
    sample(
      "event_create",
      "18:10",
      "Schedule a rehearsal for the book club.",
      "The calendar was unavailable.",
      "failed",
    ),
    sample("tasks_list", "17:05", "", "Read 8 tasks."),
    sample("task_update", "16:35", "Mark the reading list as complete.", "Task updated."),
    sample("events_list", "16:00", "", "Read 3 events."),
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
      return (["source", "action", "status"] as const).every(
        (key) => !params.has(key) || params.get(key) === entry[key],
      );
    });
    return Response.json(filtered.slice(offset, offset + limit));
  };
}
