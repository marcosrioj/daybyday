import { demoQuestions } from "./questions";
import { demoActivity } from "./activity";
import { demoAutomation } from "./automation";
import { shift } from "../src/shared/lib/time";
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
    parentId: null,
    deadline: null,
    webLink: null,
    updatedUtc: today + "T16:00:00Z",
    completedUtc: null,
    links: [],
    readOnly: false,
  };
  const examples: TaskRecord[] = [
    sample,
    {
      ...sample,
      id: "supplies",
      title: "Pick up drawing supplies",
      dueDate: shift(today, -1),
      deadline: today,
    },
    {
      ...sample,
      id: "route",
      title: "Map the waterfront walk",
      parentId: sample.id,
      description: "Start at the public market.",
      dueDate: today,
    },
    {
      ...sample,
      id: "chapter",
      title: "Read the last chapter",
      listId: "reading",
      dueDate: shift(today, 1),
      deadline: shift(today, 4),
    },
    {
      ...sample,
      id: "send",
      title: "Send the book club agenda",
      listId: "reading",
      dueDate: shift(today, 4),
      readOnly: true,
    },
    {
      ...sample,
      id: "museum",
      title: "Look up museum hours",
      dueDate: null,
      links: [
        { type: "generic", description: "Museum guide", url: "https://example.invalid/guide" },
      ],
    },
    {
      ...sample,
      id: "tickets",
      title: "Reserve workshop tickets",
      completed: true,
      completedUtc: today + "T16:00:00Z",
    },
  ];
  const records = new Map(examples.map((task) => [task.id, task]));
  const calendar = demoCalendar(today);
  const automation = demoAutomation(today);
  const activity = demoActivity(today);
  const questions = demoQuestions(today);
  const session: Session = {
    connected: true,
    configured: true,
    email: "demo@example.invalid",
    csrf: "demo",
  };
  return async (request: Request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    if (path === "/api/session") return Response.json(session);
    if (path === "/api/mcp-access" && request.method === "GET")
      return Response.json({ enabled: false, scopes: [], remoteEndpoint: null, keyId: null });
    if (path.startsWith("/api/questions")) return questions(request);
    if (path === "/api/activity") return activity(request);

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
      const record = records.get(id);
      if (record?.readOnly) return Response.json({}, { status: 403 });
      const { clearDeadline, ...changes } = draft;
      const now = new Date().toISOString();
      records.set(id, {
        ...record,
        ...changes,
        id,
        readOnly: false,
        etag: JSON.stringify(crypto.randomUUID()),
        ...(clearDeadline && { deadline: null }),
        updatedUtc: now,
        completedUtc: draft.completed ? (record?.completedUtc ?? now) : null,
      });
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
      if (record.readOnly) return Response.json({}, { status: 403 });
      for (const child of records.values()) {
        if (child.parentId === record.id) records.delete(child.id);
      }
      return Response.json(records.delete(task[1]));
    }
    if (path.startsWith("/api/automation/")) return automation(request);
    // Unsupported actions never fall back to a running host.
    return Response.json({}, { status: 501 });
  };
}
