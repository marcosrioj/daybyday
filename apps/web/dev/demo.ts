import { demoQuestions } from "./questions";
import { demoActivity } from "./activity";
import { shift } from "../src/shared/lib/time";
import { demoCalendar } from "./calendar";
import type {
  TaskRecord,
  Session,
  MailStatus,
  MailNotification,
  OpenAiStatus,
} from "../src/shared/types/contracts";

// No Google requests leave the demo. Each full reload starts a new sample session.
export function createDemo(today: string) {
  const lists = [
    { id: "demo", title: "Demo" },
    { id: "reading", title: "Reading" },
  ];
  const sample: TaskRecord = {
    id: "weekend",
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
    priority: 0,
    itemsTotal: 0,
    itemsChecked: 0,
    attachmentCount: 0,
    syncState: "local_only",
  };
  const examples: TaskRecord[] = [
    sample,
    {
      ...sample,
      id: "supplies",
      title: "Pick up drawing supplies",
      description: "Bring charcoal, a kneaded eraser and a pad of sketch paper for the studio.",
      dueDate: shift(today, -1),
      deadline: today,
    },
    {
      ...sample,
      id: "route",
      title: "Map the waterfront walk",
      parentId: sample.id,
      description: "Start at the public market. Route notes: https://example.invalid/waterfront",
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
  const notifications: MailNotification[] = [
    {
      id: crypto.randomUUID(),
      kind: "event",
      title: "Art supply delivery",
      recordId: "delivery",
      listId: null,
      createdUtc: today + "T16:00:00Z",
      read: false,
    },
    {
      id: crypto.randomUUID(),
      kind: "task",
      title: sample.title,
      recordId: sample.id,
      listId: sample.listId,
      createdUtc: today + "T15:30:00Z",
      read: true,
    },
  ];
  // The demo schedule has a second chapter date even before completion.
  // Only the first date has a writable Google Tasks record.
  function schedule() {
    return [...records.values()].flatMap((task) => {
      if (!task.dueDate) return [];
      const nextDate = task.id === "chapter" ? shift(task.dueDate, 7) : null;
      const row = {
        id: "mcp/" + task.id,
        title: task.title,
        scheduledDate: task.dueDate,
        completed: task.completed,
        recurrence: nextDate ? "Every week" : null,
        countLimited: false,
        nextDate,
        webLink: task.webLink,
        updatedUtc: task.updatedUtc,
        readOnly: true,
      };
      if (!nextDate) return [row];
      return [
        row,
        {
          ...row,
          id: "mcp/chapter-next",
          scheduledDate: nextDate,
          completed: false,
          nextDate: null,
          updatedUtc: null,
        },
      ];
    });
  }
  const activity = demoActivity(today, true);
  const calendar = demoCalendar(today, activity.record);
  const questions = demoQuestions(today, activity.recordChange);
  const session: Session = {
    authenticated: true,
    expiresUtc: new Date(Date.now() + 86_400_000).toISOString(),
    connected: true,
    configured: true,
    occurrencesConnected: true,
    occurrencesConfigured: true,
    email: "demo@example.invalid",
    csrf: "demo",
    mailConnected: true,
  };
  return async (request: Request) => {
    const url = new URL(request.url);
    const path = url.pathname;
    if (path === "/api/session") return Response.json(session);
    if (path === "/api/mail/notifications" && request.method === "GET")
      return Response.json(notifications);
    if (path === "/api/mail/notifications/read" && request.method === "PUT") {
      const { ids } = await request.json();
      for (const notice of notifications) if (ids.includes(notice.id)) notice.read = true;
      return Response.json(true);
    }
    if (path === "/api/mcp-access" && request.method === "GET")
      return Response.json({ enabled: false, scopes: [], remoteEndpoint: null, keyId: null });
    if (path === "/api/mail" && request.method === "GET")
      return Response.json({
        connected: true,
        email: session.email,
        pushConfigured: false,
        pushEndpoint: null,
        topic: null,
        subscription: null,
        serviceAccount: null,
        watching: false,
        watchExpiresUtc: null,
        triageEnabled: false,
        taskListId: null,
        zone: "America/Vancouver",
        lastSyncUtc: null,
        lastChecked: 0,
        lastSkipped: 0,
        lastIgnored: 0,
        lastCreated: 0,
        lastFailed: 0,
        lastError: null,
        failures: [],
        canModify: true,
      } satisfies MailStatus);
    if (path === "/api/openai" && request.method === "GET")
      return Response.json({
        provider: "chatgpt",
        ready: false,
        problem: "chatgpt_disconnected",
        chatGpt: {
          connected: false,
          planEnabled: false,
          email: null,
          model: null,
          effort: null,
          signIn: "idle",
          signInError: null,
          renewByUtc: null,
        },
        platform: { connected: false, keyHint: null, model: null, effort: null, savedUtc: null },
      } satisfies OpenAiStatus);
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
      const occurrences = schedule().filter(
        (row) => row.scheduledDate >= from && row.scheduledDate < to,
      );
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
        const rows = schedule();
        const date = rows.find((row) => row.id === "mcp/" + task.id)?.nextDate;
        if (!date || task.completed || date !== draft.nextDate)
          return Response.json({ errorCode: "google_task_repeat_changed" }, { status: 409 });
        const next = rows.filter(
          (row) => row.webLink === task.webLink && row.scheduledDate === date,
        );
        if (next.length > 1)
          return Response.json({ errorCode: "google_task_next_conflict" }, { status: 409 });
        if (!next.length || next[0].completed || !next[0].recurrence)
          return Response.json({ errorCode: "google_task_next_unconfirmed" }, { status: 502 });
      }
      const completed = checkNext || draft.completed;
      records.set(task.id, {
        ...task,
        completed,
        updatedUtc: now,
        completedUtc: completed ? now : null,
        etag: JSON.stringify(crypto.randomUUID()),
      });
      activity.record(
        checkNext ? "task_complete_day" : "task_completion",
        task,
        records.get(task.id),
      );
      return Response.json(task.id);
    }
    const task = path.match(/^\/api\/planning\/google-tasks\/([^/]+)$/);
    if (task && request.method === "GET") {
      const listId = url.searchParams.get("listId");
      const record = records.get(decodeURIComponent(task[1]));
      if (!record || record.listId !== (listId === "@default" ? lists[0].id : listId)) {
        return Response.json({ errorCode: "google_task_missing" }, { status: 404 });
      }
      return Response.json({ ...record, listId });
    }
    if ((request.method === "POST" && path === tasks) || (request.method === "PUT" && task)) {
      const draft = await request.json();
      const id = task?.[1] ?? crypto.randomUUID();
      if (task && records.get(id)?.etag !== draft.etag) return Response.json({}, { status: 409 });
      const record = records.get(id);
      if (record && record.listId !== draft.listId) return Response.json({}, { status: 409 });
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
      activity.record(record ? "task_update" : "task_create", record, records.get(id));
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
      activity.record("task_delete", record);
      return Response.json(records.delete(task[1]));
    }
    // Unsupported actions never fall back to a running host.
    return Response.json({}, { status: 501 });
  };
}
