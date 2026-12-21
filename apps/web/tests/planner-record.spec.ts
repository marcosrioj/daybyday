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
  await page.route("**/api/planning/google-tasks", (route) =>
    route.fulfill({ json: { connected: true, lists, tasks: [task] } }),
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
  await page.route("**/api/planning/google-tasks/van/items**", async (route) => {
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
          },
        ],
      },
    }),
  );
  await page.route("**/api/planning/history/undo**", (route) => {
    undone = true;
    writes.push("undo " + new URL(route.request().url()).searchParams.get("operation"));
    return route.fulfill({ json: "op-3" });
  });

  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto("/#/calendar/tasks/next/task/view/demo/van");
  const record = page.getByRole("article");
  await expect(record.getByRole("heading", { level: 2, name: "Pack the van" })).toBeVisible();
  await expect(record.getByText("Waiting to send to Google")).toBeVisible();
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
  await record.getByRole("button", { name: "Undo last change" }).click();
  await expect.poll(() => writes.at(-1)).toBe("undo op-2");
});

test("the Google import previews counts and reports what changed", async ({ context, page }) => {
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
    google: counts(2),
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
        googleConnected: true,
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
  await page.route("**/api/planning/sync/import", (route) =>
    route.fulfill({ json: JSON.stringify(report(true)) }),
  );
  await page.goto("/#/settings/google");
  const panel = page.getByRole("region", { name: "Import from Google" });
  await expect(panel.getByText("Saved on this device only")).toBeVisible();
  await panel.getByRole("button", { name: "Preview import" }).click();
  await expect(panel.getByRole("heading", { name: "Preview · nothing was saved" })).toBeVisible();
  await panel.getByRole("button", { name: "Import from Google" }).click();
  await expect(panel.getByRole("heading", { name: "Import complete" })).toBeVisible();
  await expect(panel).toContainText("12 created");
  await expect(panel).toContainText("One task was edited here and was left alone.");
});
