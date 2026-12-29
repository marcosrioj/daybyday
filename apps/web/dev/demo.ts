import { demoQuestions } from "./questions";
import { demoActivity } from "./activity";
import { demoBatch, demoOperations } from "./operations";
import { demoSearch } from "./search";
import { shift } from "../src/shared/lib/time";
import { demoAssistants } from "./assistants";
import { demoCalendar } from "./calendar";
import { demoSms } from "./sms";
import type {
  Encryption,
  Schema,
  Integration,
  McpAccess,
  TaskRecord,
  Session,
  CalendarRecord,
  MailStatus,
  MailNotification,
  OpenAiStatus,
} from "../src/shared/types/contracts";

// No request leaves the demo. Each full reload starts a new sample session. Text messages are simulated where they are
// on, and otherwise the demo behaves like a host without them.
export function createDemo(today: string, { messages = false } = {}) {
  const tasks = "/api/planning/tasks";
  const lists = [
    { id: "demo", title: "Demo" },
    { id: "reading", title: "Reading" },
  ];
  // Lists follow the server's rules: unique names, and a list with tasks needs a destination for them.
  async function taskLists(request: Request, id: string | undefined, url: URL) {
    const invalid = (code: string, status = 422) => Response.json({ errorCode: code }, { status });
    if (request.method === "POST" && !id) {
      const title = String((await request.json()).title ?? "").trim();
      if (
        !title ||
        title.length > 200 ||
        lists.some((l) => l.title.toLowerCase() === title.toLowerCase())
      )
        return invalid("invalid_task_list");
      const created = { id: crypto.randomUUID(), title };
      lists.push(created);
      return Response.json(created.id);
    }
    const list = lists.find((l) => l.id === id);
    if (!list) return invalid("task_missing", 404);
    if (request.method === "PUT") {
      const title = String((await request.json()).title ?? "").trim();
      if (
        !title ||
        title.length > 200 ||
        lists.some((l) => l !== list && l.title.toLowerCase() === title.toLowerCase())
      )
        return invalid("invalid_task_list");
      list.title = title;
      return Response.json(list.id);
    }
    if (request.method === "DELETE") {
      const moveTo = url.searchParams.get("moveTo");
      const remove = url.searchParams.get("deleteTasks") === "true";
      const inList = [...records.values()].filter((t) => t.listId === list.id);
      if (moveTo && remove) return invalid("invalid_task_list");
      if (moveTo && (moveTo === list.id || !lists.some((l) => l.id === moveTo)))
        return invalid("invalid_task_list");
      if (inList.length && !moveTo && !remove) return invalid("task_list_not_empty", 409);
      const destination = lists.find((l) => l.id === moveTo);
      for (const t of inList) {
        if (moveTo)
          records.set(t.id, { ...t, listId: moveTo, etag: JSON.stringify(crypto.randomUUID()) });
        else records.delete(t.id);
        activity.recordChange(
          moveTo ? "task_update" : "task_delete",
          `list=${moveTo ?? list.id} task=${t.id}`,
          { List: list.title },
          { List: destination?.title ?? null },
        );
      }
      lists.splice(lists.indexOf(list), 1);
      return Response.json(true);
    }
    return invalid("not_supported", 501);
  }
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
      recurrence: "RRULE:FREQ=WEEKLY",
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
  // The dates that open repeating tasks fall on in a range. The demo only repeats by the day or week.
  function schedule(from: string, to: string) {
    return [...records.values()].flatMap((task) => {
      const rule = task.recurrence;
      if (!rule || !task.dueDate || task.completed) return [];
      const step = rule.includes("FREQ=DAILY") ? 1 : 7;
      const dates: string[] = [];
      for (let date = task.dueDate; date < to; date = shift(date, step))
        if (date >= from) dates.push(date);
      return dates.map((scheduledDate) => ({
        id: task.id,
        listId: task.listId,
        title: task.title,
        scheduledDate,
        recurrence: rule,
      }));
    });
  }
  const newEtag = () => JSON.stringify(crypto.randomUUID());
  // Like the server, completing a repeating task opens it again on its next date.
  function complete(task: TaskRecord, completed: boolean) {
    const now = new Date().toISOString();
    const next =
      completed && task.dueDate
        ? schedule(shift(task.dueDate, 1), shift(task.dueDate, 8)).find((row) => row.id === task.id)
        : undefined;
    records.set(task.id, {
      ...task,
      completed,
      updatedUtc: now,
      completedUtc: completed ? now : null,
      etag: newEtag(),
    });
    if (next) {
      const id = crypto.randomUUID();
      records.set(id, { ...task, id, dueDate: next.scheduledDate, updatedUtc: now });
    }
    activity.record("task_completion", task, records.get(task.id));
  }
  // One edit of a batch. A task moves to another list with its subtasks, and a subtask never moves alone.
  async function patch({ id, task: { etag, ...changes } }: Schema["TaskPatchItemDto"]) {
    const task = records.get(id);
    const refuse = (status: number) => Response.json({}, { status });
    if (!task) return refuse(404);
    if (task.etag !== etag) return refuse(409);
    if (task.readOnly) return refuse(403);
    const { completed, listId, dueDate, priority } = changes;
    if (completed != null) {
      complete(task, completed);
      return Response.json(id);
    }
    if ((listId && task.parentId) || (dueDate === null && task.recurrence)) return refuse(422);
    const moved = [...records.values()].filter((row) => listId && row.parentId === id);
    for (const row of [task, ...moved])
      records.set(row.id, {
        ...row,
        ...(listId && { listId }),
        ...(row === task && dueDate !== undefined && { dueDate }),
        ...(row === task && priority != null && { priority }),
        updatedUtc: new Date().toISOString(),
        etag: newEtag(),
      });
    activity.record("task_update", task, records.get(id));
    return Response.json(id);
  }
  const operations = demoOperations(
    () => new Map(records),
    (id, before) => {
      if (before) records.set(id, { ...before, etag: newEtag() });
      else records.delete(id);
    },
  );
  const activity = demoActivity(today, true);
  const calendar = demoCalendar(today, activity.record);
  const questions = demoQuestions(today, activity.recordChange);
  const assistants = demoAssistants(today, activity.recordChange);
  const eventAddress = (id: string) =>
    "http://127.0.0.1/api/planning/calendar/" + encodeURIComponent(id);
  // What text messages read and change in the planner.
  const planner = {
    async find(kind: string, id: string) {
      if (kind === "task") {
        const task = records.get(id);
        if (!task) return undefined;
        const { title, dueDate: date, completed, etag } = task;
        return { title, date, completed, etag };
      }
      const found = await calendar(new Request(eventAddress(id)));
      if (!found.ok) return undefined;
      const { title, startUtc, endUtc, dueDate, location, etag }: CalendarRecord =
        await found.json();
      return { title, startUtc, endUtc, date: startUtc ? null : dueDate, location, etag };
    },
    addTask(title: string) {
      const id = crypto.randomUUID();
      const updatedUtc = new Date().toISOString();
      records.set(id, { ...sample, id, title, dueDate: null, updatedUtc, etag: newEtag() });
      activity.record("task_create", undefined, records.get(id));
      return id;
    },
    async change(kind: string, id: string, change: Schema["SmsChangeDto"]) {
      const { startUtc, endUtc, date, location, note } = change;
      const added = (description: string) => [description, note].filter(Boolean).join("\n");
      const task = records.get(id);
      if (kind === "task" && task) {
        const { dueDate, description } = task;
        records.set(id, {
          ...task,
          dueDate: date ?? dueDate,
          description: added(description),
          etag: newEtag(),
        });
        activity.record("task_update", task, records.get(id));
        return;
      }
      const event: CalendarRecord = await (await calendar(new Request(eventAddress(id)))).json();
      const body = JSON.stringify({
        ...event,
        ...(startUtc && { startUtc, endUtc, dueDate: null, endDate: null }),
        ...(date && { dueDate: date, endDate: shift(date, 1) }),
        location: location ?? event.location,
        description: added(event.description),
      });
      await calendar(new Request(eventAddress(id), { method: "PUT", body }));
    },
  };
  const sms = demoSms(today, planner, activity.recordChange, messages);
  // As in a new account: a key from the start that may change at once, and then once a month.
  let encryption: Encryption = { encrypted: true, available: true };
  function changeKey() {
    if (encryption.nextChangeUtc)
      return Response.json({ errorCode: "key_change_too_soon" }, { status: 409 });
    const now = new Date();
    const next = new Date(now);
    next.setUTCMonth(now.getUTCMonth() + 1);
    encryption = {
      ...encryption,
      changedUtc: now.toISOString(),
      nextChangeUtc: next.toISOString(),
    };
    const name = "Encryption key";
    activity.recordChange(
      "encryption_key_change",
      "encryption",
      { [name]: null },
      { [name]: "Changed" },
    );
    return Response.json(true);
  }
  const session: Session = {
    authenticated: true,
    expiresUtc: new Date(Date.now() + 86_400_000).toISOString(),
    email: "demo@example.invalid",
    csrf: "demo",
    role: "admin",
    providers: [{ id: "google", name: "Google" }],
  };
  async function handle(request: Request): Promise<Response> {
    const url = new URL(request.url);
    const path = url.pathname;
    if (path === "/api/session") return Response.json(session);
    if (path === "/api/planning/history/undo" && request.method === "POST") {
      const kind = url.searchParams.get("kind");
      if (kind === "event") return calendar(request);
      if (kind === "question") return questions(request);
      return operations.undo(url.searchParams.get("operation"));
    }
    if (path === "/api/overview/search") {
      const zone = url.searchParams.get("zone")!;
      const from = url.searchParams.get("from") ?? today;
      const range = new URLSearchParams({ from, to: shift(from, 62), zone });
      const read = async (address: string) =>
        (await handle(new Request(new URL("/api/" + address, url)))).json();
      const { events } = await read("planning/calendar?" + range);
      const { items } = await read("questions?limit=100");
      return Response.json(
        demoSearch(url, { tasks: [...records.values()], events, questions: items }),
      );
    }
    if (path === "/api/mail/notifications" && request.method === "GET")
      return Response.json(notifications);
    if (path === "/api/mail/notifications/read" && request.method === "PUT") {
      const { ids } = await request.json();
      for (const notice of notifications) if (ids.includes(notice.id)) notice.read = true;
      return Response.json(true);
    }
    if (path === "/api/mcp-access" && request.method === "GET")
      return Response.json({
        address: "https://mcp.example.invalid/00000000-0000-4000-8000-000000000001",
        oAuthEnabled: true,
      } satisfies McpAccess);
    if (path === "/api/integrations" && request.method === "GET")
      return Response.json([
        {
          provider: "google",
          name: "Google",
          configured: true,
          connected: true,
          needsReconnect: false,
          email: session.email,
          connectedUtc: today + "T15:00:00Z",
          capabilities: ["tasks", "calendar", "mail", "mail_manage"].map((id) => ({
            id,
            granted: true,
          })),
        },
      ] satisfies Integration[]);
    if (path === "/api/mcp-access/settings" || path.startsWith("/api/oauth/"))
      return assistants(request);
    if (path === "/api/encryption") return Response.json(encryption);
    if (path === "/api/encryption/key" && request.method === "POST") return changeKey();
    if (path === "/api/mail" && request.method === "GET")
      return Response.json({
        connected: true,
        provider: "google",
        email: session.email,
        pushConfigured: false,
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
    if (path === "/api/openai" && request.method === "GET") {
      const ready = { ready: true, problem: null, model: "sample-model", effort: "low" };
      return Response.json({ mail: ready, sms: ready } satisfies OpenAiStatus);
    }
    if (path === "/api/sms" || /^\/api\/(admin\/)?sms\//.test(path + "/")) return sms(request);
    if (messages && path.startsWith("/api/admin/variables")) return sms(request);
    if (path.startsWith("/api/questions")) return questions(request);
    if (path === "/api/activity") return activity(request);

    if (path.startsWith("/api/planning/calendar")) return calendar(request);
    if (path === tasks && request.method === "GET") {
      return Response.json({ lists, tasks: [...records.values()] });
    }
    if (path === tasks + "/occurrences" && request.method === "GET") {
      const from = url.searchParams.get("from") ?? "";
      const to = url.searchParams.get("to") ?? "";
      return Response.json({ occurrences: schedule(from, to) });
    }
    if (path === tasks + "/batch" && request.method === "PATCH")
      return demoBatch<Schema["TaskPatchItemDto"]>(await request.json(), patch);
    if (path === tasks + "/batch/delete" && request.method === "POST") {
      const items: Schema["TaskBatchDeleteItemDto"][] = await request.json();
      // A subtask that went with its task counts as deleted.
      const present = new Set(records.keys());
      return demoBatch(items, ({ id, listId, etag }) =>
        present.has(id) && !records.has(id)
          ? Promise.resolve(Response.json(true))
          : handle(
              new Request(new URL(tasks + "/" + id + "?" + new URLSearchParams({ listId }), url), {
                method: "DELETE",
                headers: { "If-Match": etag },
              }),
            ),
      );
    }
    const completion = path.match(/^\/api\/planning\/tasks\/([^/]+)\/completion$/);
    if (completion && request.method === "PUT") {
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
      complete(task, draft.completed);
      return Response.json(task.id);
    }
    const found = path.match(/^\/api\/planning\/tasks\/find\/([^/]+)$/);
    if (found && request.method === "GET") {
      const record = records.get(decodeURIComponent(found[1]));
      return record
        ? Response.json(record)
        : Response.json({ errorCode: "task_missing" }, { status: 404 });
    }
    const task = path.match(/^\/api\/planning\/tasks\/([^/]+)$/);
    if ((request.method === "POST" && path === tasks) || (request.method === "PUT" && task)) {
      const draft = await request.json();
      const id = task?.[1] ?? crypto.randomUUID();
      if (task && records.get(id)?.etag !== draft.etag) return Response.json({}, { status: 409 });
      const record = records.get(id);
      if (record && record.listId !== draft.listId) return Response.json({}, { status: 409 });
      if (record?.readOnly) return Response.json({}, { status: 403 });
      const { clearDeadline, recurrence, ...changes } = draft;
      const now = new Date().toISOString();
      records.set(id, {
        ...record,
        ...changes,
        // The server keeps the rule when it is left out, and "none" stops the repeat.
        ...(recurrence !== undefined && { recurrence: recurrence === "none" ? null : recurrence }),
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
        if (child.parentId !== record.id) continue;
        records.delete(child.id);
        activity.record("task_delete", child);
      }
      activity.record("task_delete", record);
      return Response.json(records.delete(task[1]));
    }
    const listRoute = path.match(/^\/api\/planning\/task-lists(?:\/([^/]+))?$/);
    if (listRoute) return taskLists(request, listRoute[1], url);
    // Unsupported actions never fall back to a running host.
    return Response.json({}, { status: 501 });
  }
  return (request: Request) =>
    request.method !== "GET" && new URL(request.url).pathname.startsWith(tasks)
      ? operations.change(() => handle(request))
      : handle(request);
}
