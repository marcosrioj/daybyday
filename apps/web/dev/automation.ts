import { Temporal } from "@js-temporal/polyfill";
import { simpleSchedule } from "../src/domains/automation/schedule";
import type { Routine, Run } from "../src/shared/types/contracts";

// The browser demo previews the daily and weekly presets from the next sample day.
function preview(today: string, cron: string, zone: string) {
  const schedule = simpleSchedule(cron);
  const times: string[] = [];
  if (!schedule) return times;
  const { weekday, hour, minute } = schedule;
  const date = Temporal.PlainDate.from(today);
  for (let offset = 1; offset <= 35 && times.length < 5; offset++) {
    const day = date.add({ days: offset });
    const matches =
      weekday === "*" ||
      (weekday === "1-5" ? day.dayOfWeek <= 5 : day.dayOfWeek % 7 === Number(weekday));
    if (!matches) continue;
    times.push(
      day
        .toZonedDateTime({
          timeZone: zone,
          plainTime: { hour: Number(hour), minute: Number(minute) },
        })
        .toInstant()
        .toString(),
    );
  }
  return times;
}

// Synthetic schedules stay in memory. No worker runs in the browser.
export function demoAutomation(today: string) {
  const routines: Routine[] = [
    {
      id: "plan",
      kind: "plan",
      name: "Plan my day",
      version: 1,
      zone: "America/Vancouver",
      cron: "0 8 * * 1-5",
      paused: false,
      nextUtc: preview(today, "0 8 * * 1-5", "America/Vancouver"),
    },
    {
      id: "review",
      kind: "review",
      name: "Review overdue tasks",
      version: 1,
      zone: "America/Vancouver",
      cron: "0 17 * * *",
      paused: true,
      nextUtc: [],
    },
    {
      id: "weekly",
      kind: "weekly",
      name: "Weekly summary",
      version: 1,
      zone: "America/Vancouver",
      cron: "0 16 * * 5",
      paused: true,
      nextUtc: [],
    },
  ];
  const runs: Run[] = [
    {
      id: "pending",
      routineId: "plan",
      scheduledUtc: today + "T16:05:00Z",
      finishedUtc: null,
      status: "queued",
      summary: "",
    },
    {
      id: "morning",
      routineId: "plan",
      scheduledUtc: today + "T16:00:00Z",
      finishedUtc: today + "T16:00:01Z",
      status: "completed",
      summary: "Simulation · 3 tasks due by today.",
    },
    {
      id: "retry",
      routineId: "review",
      scheduledUtc: today + "T15:30:00Z",
      finishedUtc: today + "T15:30:01Z",
      status: "failed",
      summary: "The task list was unavailable.",
    },
  ];

  return async (request: Request) => {
    const path = new URL(request.url).pathname;
    if (request.method === "GET" && path === "/api/automation/routines")
      return Response.json(routines);
    if (request.method === "GET" && path === "/api/automation/runs") return Response.json(runs);
    if (request.method === "POST") {
      const cancel = path.match(/^\/api\/automation\/runs\/([^/]+)\/cancel$/);
      if (cancel) {
        const run = runs.find((row) => row.id === cancel[1]);
        if (!run || run.status !== "queued") return Response.json({}, { status: 409 });
        run.status = "cancelled";
        run.finishedUtc = new Date().toISOString();
        return Response.json(true);
      }
      const run = path.match(/^\/api\/automation\/routines\/([^/]+)\/run$/);
      if (run) {
        const { id, simulate } = await request.json();
        const stamp = new Date().toISOString();
        runs.unshift({
          id,
          routineId: run[1],
          scheduledUtc: stamp,
          finishedUtc: stamp,
          status: "completed",
          summary: simulate ? "Simulation · 3 sample tasks." : "Demo · 3 sample tasks.",
        });
        return Response.json(id);
      }
    }
    const update = request.method === "PUT" && path.startsWith("/api/automation/routines/");
    const create = request.method === "POST" && path === "/api/automation/routines";
    const check = request.method === "POST" && path === "/api/automation/preview";
    if (update || create || check) {
      const draft = await request.json();
      const nextUtc = preview(today, draft.cron, draft.zone);
      if (!nextUtc.length) return Response.json({ errorCode: "bad_schedule" }, { status: 422 });
      if (check) return Response.json(nextUtc);
      if (create) routines.push({ ...draft, nextUtc, version: 1 });
      else {
        const row = routines.find((row) => row.id === path.split("/").at(-1));
        if (!row || row.version !== draft.version) return Response.json({}, { status: 409 });
        Object.assign(row, draft, { version: row.version + 1, nextUtc });
        for (const run of runs) {
          if (run.routineId === row.id && run.status === "queued") run.status = "cancelled";
        }
      }
      return Response.json(draft.id);
    }
    return Response.json({}, { status: 501 });
  };
}
