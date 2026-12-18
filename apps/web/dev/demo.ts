import { demoCalendar } from "./calendar";
import type { TaskRecord, Session } from "../src/shared/types/contracts";

// No Google requests leave the demo. Each full reload starts a new sample session.
export function createDemo(today: string) {
  const lists = [
    { id: "demo", title: "Demo" },
    { id: "reading", title: "Reading" },
  ];
  const sample: TaskRecord = {
    id: crypto.randomUUID(),
    listId: lists[0].id,
    etag: '"first"',
    title: "Plan the weekend",
    description: "",
    dueDate: today,
    completed: false,
    readOnly: false,
  };
  const records = new Map([[sample.id, sample]]);
  const calendar = demoCalendar();
  const session: Session = { initialized: true, unlocked: true, idleMinutes: 60, csrf: "demo" };
  return async (request: Request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    if (path === "/api/session") return Response.json(session);
    if (!session.unlocked) return Response.json({}, { status: 401 });
    if (path === "/api/session/lock") {
      session.unlocked = false;
      return Response.json(true);
    }
    if (path === "/api/session/activity") return Response.json(true);

    if (path.startsWith("/api/planning/calendar")) return calendar(request);
    const tasks = "/api/planning/google-tasks";
    if (path === tasks && request.method === "GET") {
      return Response.json({ connected: true, lists, tasks: [...records.values()] });
    }
    const task = path.match(/^\/api\/planning\/google-tasks\/([^/]+)$/);
    if ((request.method === "POST" && path === tasks) || (request.method === "PUT" && task)) {
      const draft = await request.json();
      const id = task?.[1] ?? crypto.randomUUID();
      if (task && records.get(id)?.etag !== draft.etag) return Response.json({}, { status: 409 });
      records.set(id, { ...draft, id, readOnly: false, etag: JSON.stringify(crypto.randomUUID()) });
      return Response.json(id);
    }
    if (task && request.method === "DELETE") {
      const record = records.get(task[1]);
      if (
        !record ||
        record.etag !== request.headers.get("If-Match") ||
        record.listId !== url.searchParams.get("listId")
      ) {
        return Response.json({}, { status: 409 });
      }
      return Response.json(records.delete(task[1]));
    }
    if (request.method === "GET") {
      switch (path) {
        case "/api/operations/backups":
          return Response.json({ path: "Demo", hours: 6, items: [] });
        case "/api/mcp-access":
          return Response.json({ enabled: false, keyId: null, scopes: [] });
        case "/api/webauthn/status":
          return Response.json({ enabled: false });
        case "/api/automation/routines":
        case "/api/automation/runs":
          return Response.json([]);
      }
    }
    // Unsupported actions never fall back to a running host.
    return Response.json({}, { status: 501 });
  };
}
