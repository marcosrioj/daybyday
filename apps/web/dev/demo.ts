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
      webLink: "https://tasks.google.com/task/chapter",
      title: "Read the last chapter",
      listId: "reading",
      dueDate: shift(today, 1),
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
  const nextDate = (task: TaskRecord) =>
    task.id === "chapter" && task.dueDate ? shift(task.dueDate, 7) : null;
  const calendar = demoCalendar(today);
  const automation = demoAutomation(today);
  const activity = demoActivity(today);
  const questions = demoQuestions(today);
  const session: Session = {
    connected: true,
    configured: true,
    occurrencesConnected: true,
    occurrencesConfigured: true,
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
    if (path === tasks + "/occurrences" && request.method === "GET") {
      const from = url.searchParams.get("from") ?? "";
      const to = url.searchParams.get("to") ?? "";
      const occurrences = [...records.values()]
        .filter((task) => task.dueDate && task.dueDate >= from && task.dueDate < to)
        .map((task) => ({
          id: "mcp/" + task.id,
          title: task.title,
          scheduledDate: task.dueDate,
          completed: task.completed,
          recurrence: task.id === "chapter" ? "Every week" : null,
          countLimited: false,
          nextDate: nextDate(task),
          webLink: task.webLink,
          updatedUtc: task.updatedUtc,
          readOnly: true,
        }));
      return Response.json({ connected: true, occurrences });
    }
    const completion = path.match(
      /^\/api\/planning\/google-tasks\/([^/]+)\/(completion|complete-day)$/,
    );
    const checkNext = completion?.[2] === "complete-day";
    if (completion && request.method === (checkNext ? "POST" : "PUT")) {
      const draft = await request.json();
      const task = records.get(completion[1]);
      if (
        !task ||
        task.etag !== draft.etag ||
        task.listId !== draft.listId ||
        task.dueDate !== draft.dueDate
      )
        return Response.json({}, { status: 409 });
      if (task.readOnly) return Response.json({}, { status: 403 });
      const now = new Date().toISOString();
      if (checkNext) {
        const date = nextDate(task);
        if (!date || task.completed || date !== draft.nextDate)
          return Response.json({ errorCode: "google_task_repeat_changed" }, { status: 409 });
        const matches = [...records.values()].filter(
          (next) =>
            next.listId === task.listId && next.title === task.title && next.dueDate === date,
        );
        const [next] = matches;
        if (
          matches.length > 1 ||
          (next && (next.completed || next.readOnly || next.description !== task.description))
        )
          return Response.json({ errorCode: "google_task_next_conflict" }, { status: 409 });
        if (!next) {
          const id = crypto.randomUUID();
          records.set(id, {
            ...task,
            id,
            webLink: "https://tasks.google.com/task/" + id,
            dueDate: date,
            etag: JSON.stringify(crypto.randomUUID()),
            updatedUtc: now,
          });
        }
      }
      const completed = checkNext || draft.completed;
      records.set(task.id, {
        ...task,
        completed,
        updatedUtc: now,
        completedUtc: completed ? now : null,
        etag: JSON.stringify(crypto.randomUUID()),
      });
      return Response.json(task.id);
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
