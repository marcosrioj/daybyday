import { createHash } from "node:crypto";
import { expect, test } from "@playwright/test";
import { createItem } from "../src/domains/planning/items";
import { fixtures, lists } from "./fixtures";

const today = "2026-12-17";

test("a task shows its sync state, checklist, attachments and history with undo", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date(today + "T20:00:00Z"));
  const task = {
    ...createItem(lists[0], "2026-12-19", "Pack the van"),
    id: "van",
    etag: '"v3"',
    priority: 3,
    itemsTotal: 2,
    itemsChecked: 1,
    syncState: "pending_push",
  };
  await page.route("**/api/planning/tasks", (route) =>
    route.fulfill({ json: { lists, tasks: [task] } }),
  );
  let items = [
    {
      id: "a",
      taskId: "van",
      key: null,
      text: "Tarp",
      checked: true,
      checkedUtc: null,
      position: 0,
    },
    {
      id: "b",
      taskId: "van",
      key: null,
      text: "Straps",
      checked: false,
      checkedUtc: null,
      position: 1,
    },
  ];
  const writes: string[] = [];
  const checklist = () => ({
    taskId: "van",
    etag: task.etag,
    itemsTotal: items.length,
    itemsChecked: items.filter((item) => item.checked).length,
    items,
  });
  await page.route("**/api/planning/tasks/van/items**", async (route) => {
    const request = route.request();
    if (request.method() === "GET") return route.fulfill({ json: checklist() });
    if (request.method() === "PATCH") {
      const id = new URL(request.url()).pathname.split("/").pop();
      const body = request.postDataJSON() as { checked: boolean };
      items = items.map((item) => (item.id === id ? { ...item, checked: body.checked } : item));
      writes.push("toggle " + id + " " + body.checked);
      return route.fulfill({ json: true });
    }
    const body = request.postDataJSON() as { text: string };
    items = [
      ...items,
      {
        id: "c",
        taskId: "van",
        key: null,
        text: body.text,
        checked: false,
        checkedUtc: null,
        position: 2,
      },
    ];
    writes.push("add " + body.text);
    return route.fulfill({ json: "c" });
  });
  await page.route("**/api/planning/attachments?**", (route) =>
    route.fulfill({
      json: [
        {
          id: "f1",
          kind: "task",
          ownerId: "van",
          fileName: "route.txt",
          contentType: "text/plain",
          sizeBytes: 2048,
          sha256: "0".repeat(64),
          createdUtc: today + "T10:00:00Z",
        },
      ],
    }),
  );
  let undone = false;
  await page.route("**/api/planning/history?**", (route) =>
    route.fulfill({
      json: {
        hasMore: false,
        versions: [
          {
            id: "h2",
            kind: "task",
            recordId: "van",
            version: 3,
            operation: "update",
            operationId: "op-2",
            source: "mcp",
            createdUtc: today + "T11:00:00Z",
            undone,
            fields: ["description"],
            records: 3,
          },
          {
            id: "h1",
            kind: "task",
            recordId: "van",
            version: 1,
            operation: "create",
            operationId: "op-1",
            source: "web",
            createdUtc: today + "T09:00:00Z",
            undone: false,
            fields: [],
            records: 1,
          },
        ],
      },
    }),
  );
  await page.route("**/api/planning/history/undo**", (route) => {
    undone = true;
    writes.push("undo " + new URL(route.request().url()).searchParams.get("operation"));
    return route.fulfill({ json: { operation: "op-3", restored: ["van"] } });
  });

  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto("/#/calendar/tasks/next/task/view/demo/van");
  const record = page.getByRole("article");
  await expect(record.getByRole("heading", { level: 2, name: "Pack the van" })).toBeVisible();
  await expect(record.getByText("Waiting to be sent")).toBeVisible();
  await expect(record.getByText("High", { exact: true })).toBeVisible();

  await expect(record.getByRole("heading", { name: "Checklist · 1 of 2" })).toBeVisible();
  await record.getByRole("checkbox", { name: "Straps" }).click();
  await expect(record.getByRole("heading", { name: "Checklist · 2 of 2" })).toBeVisible();
  await record.getByLabel("New checklist item").fill("Gloves");
  await record.getByRole("button", { name: "Add item" }).click();
  await expect(record.getByText("Gloves")).toBeVisible();
  expect(writes).toEqual(["toggle b true", "add Gloves"]);

  await expect(record.getByRole("heading", { name: "Attachments · 1" })).toBeVisible();
  await expect(record.getByText("route.txt · 2.0 KB")).toBeVisible();

  await expect(record.getByText(/Edited · description/)).toBeVisible();
  const together = record.getByText("The last change was made to 3 records together.");
  await expect(together).toBeVisible();
  await record.getByRole("button", { name: "Undo last change" }).click();
  await expect.poll(() => writes.at(-1)).toBe("undo op-2");
  await expect(together).toHaveCount(0);
});

test("a PDF of the largest size is sent whole, and a larger one is refused before it is sent", async ({
  context,
  page,
}) => {
  await fixtures(context);
  const task = { ...createItem(lists[0], today, "Read the report"), id: "report", etag: '"v1"' };
  await page.route("**/api/planning/tasks", (route) =>
    route.fulfill({ json: { lists, tasks: [task] } }),
  );
  const largest = 10 * 1024 * 1024;
  const file = (name: string, size: number) => ({
    name,
    mimeType: "application/pdf",
    buffer: Buffer.concat([Buffer.from("%PDF-1.7\n"), Buffer.alloc(size - 9, "0123456789abcdef")]),
  });
  // Firefox gives a test no body of this size, so the page keeps what it sent.
  await page.addInitScript(() => {
    const sent: string[] = [];
    const send = window.fetch;
    Object.assign(window, { sent });
    window.fetch = (address, init) => {
      if (init?.method === "POST" && String(address).includes("/planning/attachments?"))
        sent.push(String(init.body));
      return send(address, init);
    };
  });
  const sent = () =>
    page.evaluate(async () => {
      const hex = (byte: number) => byte.toString(16).padStart(2, "0");
      const bodies = (window as unknown as { sent: string[] }).sent;
      return Promise.all(
        bodies.map(async (body) => {
          const { fileName, contentType, contentBase64 } = JSON.parse(body);
          const bytes = Uint8Array.from(atob(contentBase64), (c) => c.charCodeAt(0));
          const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
          return { fileName, contentType, sha256: Array.from(digest, hex).join("") };
        }),
      );
    });
  const pdf = file("report.pdf", largest);
  const sha256 = createHash("sha256").update(pdf.buffer).digest("hex");
  let saved = false;
  await page.route("**/api/planning/attachments?**", (route) => {
    if (route.request().method() === "GET")
      return route.fulfill({
        json: saved
          ? [
              {
                id: "f1",
                kind: "task",
                ownerId: "report",
                fileName: pdf.name,
                contentType: pdf.mimeType,
                sizeBytes: largest,
                sha256,
                createdUtc: today + "T10:00:00Z",
              },
            ]
          : [],
      });
    // The second file that arrives is refused for its size, as a server with a lower bound would.
    if (saved) return route.fulfill({ status: 413, json: { errorCode: "request_too_large" } });
    saved = true;
    return route.fulfill({ json: "f1" });
  });

  await page.goto("/#/calendar/tasks/today/task/view/demo/report");
  const record = page.getByRole("article");
  const input = record.getByLabel("Attach a file");
  await input.setInputFiles(pdf);
  await expect(record.getByText("report.pdf · 10.0 MB")).toBeVisible();
  expect(await sent()).toEqual([{ fileName: pdf.name, contentType: pdf.mimeType, sha256 }]);

  await input.setInputFiles(file("larger.pdf", largest + 1));
  await expect(record.getByRole("alert")).toHaveText("Choose a file of up to 10 MB.");
  expect(await sent()).toHaveLength(1);

  await input.setInputFiles(file("other.pdf", 70_000));
  await expect(record.getByRole("alert")).toContainText("too large to save");
});

test("the import previews counts and reports what changed", async ({ context, page }) => {
  await fixtures(context);
  const counts = (n: number) => ({
    taskLists: n,
    tasks: n * 3,
    subtasks: n,
    openTasks: n * 2,
    events: n * 4,
    series: n,
    exceptions: 0,
  });
  const report = (saved: boolean) => ({
    connected: true,
    before: counts(0),
    remote: counts(2),
    after: counts(saved ? 2 : 0),
    created: 12,
    updated: 0,
    unchanged: 0,
    skipped: 1,
    notes: ["One task was edited here and was left alone."],
  });
  await page.route("**/api/planning/sync/status", (route) =>
    route.fulfill({
      json: {
        connected: true,
        lastSyncedUtc: null,
        synced: 0,
        pendingPush: 1,
        pendingPull: 0,
        conflict: 0,
        localOnly: 4,
      },
    }),
  );
  await page.route("**/api/planning/sync/import-preview", (route) =>
    route.fulfill({ json: report(false) }),
  );
  await page.route("**/api/planning/sync/import", (route) => route.fulfill({ json: report(true) }));
  await page.goto("/#/settings/integrations");
  const panel = page.getByRole("region", { name: "Import from Google" });
  await expect(panel.getByText("Only in DayByDay")).toBeVisible();
  await panel.getByRole("button", { name: "Preview import" }).click();
  await expect(panel.getByRole("heading", { name: "Preview · nothing was saved" })).toBeVisible();
  await panel.getByRole("button", { name: "Import from Google" }).click();
  await expect(panel.getByRole("heading", { name: "Import complete" })).toBeVisible();
  await expect(panel).toContainText("12 created");
  await expect(panel).toContainText("One task was edited here and was left alone.");
});
