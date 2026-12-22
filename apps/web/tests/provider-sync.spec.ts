import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

const status = (conflict: number) => ({
  connected: true,
  lastSyncedUtc: "2026-12-17T20:00:00Z",
  synced: 4,
  pendingPush: 2,
  pendingPull: 1,
  conflict,
  localOnly: 3,
  syncEnabled: true,
  retrying: 1,
  truncated: 1,
  nextAttemptUtc: "2026-12-17T20:05:00Z",
  lastError: "provider_unavailable",
  lastPullUtc: "2026-12-17T19:55:00Z",
});

const conflict = (id: string, remote: unknown) => ({
  provider: "google",
  kind: "task",
  id,
  title: "Quarterly report",
  reason: remote == null ? "task_missing" : "changed_both_sides",
  detectedUtc: "2026-12-17T20:00:00Z",
  local: { title: "Quarterly report, my edit", description: "Written here", completed: false },
  remote,
});

test("provider sync shows what waits, runs on demand and lets the user settle each conflict", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T20:00:00Z"));
  let open = [
    conflict("11111111-1111-4111-8111-111111111111", {
      title: "Quarterly report, Google's edit",
      description: "Written in Google",
    }),
    conflict("22222222-2222-4222-8222-222222222222", null),
  ];
  const calls: string[] = [];
  await page.route("**/api/planning/sync/status", (route) =>
    route.fulfill({ json: status(open.length) }),
  );
  await page.route("**/api/planning/sync/conflicts", (route) =>
    route.fulfill({ json: { conflicts: open } }),
  );
  await page.route("**/api/planning/sync/conflicts/task/*", (route) => {
    const url = new URL(route.request().url());
    const id = url.pathname.split("/").at(-1)!;
    calls.push(`${id.slice(0, 2)} ${url.searchParams.get("keep")}`);
    open = open.filter((item) => item.id !== id);
    return route.fulfill({ json: true });
  });
  await page.route("**/api/planning/sync/run", (route) => {
    calls.push("run");
    return route.fulfill({
      json: JSON.stringify({
        connected: true,
        paused: false,
        created: 1,
        updated: 2,
        unchanged: 9,
        skipped: 0,
        pushed: 3,
        retrying: 1,
        conflicts: 2,
        truncated: 1,
        notes: [],
      }),
    });
  });
  await page.goto("/#/settings/integrations");
  const panel = page.getByRole("region", { name: "Google sync" });
  await expect(panel.getByText("Sync is on.")).toBeVisible();
  await expect(panel.getByText("Waiting to be sent").locator("..")).toContainText("2");
  await expect(panel.getByText("Retrying after a failure").locator("..")).toContainText(
    "provider_unavailable",
  );
  await expect(panel).toContainText("Google keeps shorter descriptions than DayByDay.");

  await panel.getByRole("button", { name: "Sync now" }).click();
  await expect(panel.getByRole("status")).toHaveText(
    "Pushed 3 · read 3 changes · 1 waiting to retry · 2 in conflict",
  );
  expect(calls).toEqual(["run"]);

  // Both versions are shown side by side, and nothing changes until a choice is made.
  const both = panel.getByRole("article", { name: "Conflict: Quarterly report" }).first();
  await expect(both).toContainText("Changed here and in Google");
  await expect(both).toContainText("Quarterly report, my edit");
  await expect(both).toContainText("Quarterly report, Google's edit");
  await both.getByRole("button", { name: "Keep Google's" }).click();
  await expect.poll(() => calls.at(-1)).toBe("11 theirs");

  // A record that Google does not hold offers to send it to Google again or delete it here too.
  await expect(panel.getByRole("article")).toHaveCount(1);
  const gone = panel.getByRole("article", { name: "Conflict: Quarterly report" });
  await expect(gone).toContainText("Deleted in Google");
  await expect(gone).toContainText("Google no longer has this record");
  await gone.getByRole("button", { name: "Keep it and send it to Google again" }).click();
  await expect.poll(() => calls.at(-1)).toBe("22 mine");
  await expect(panel.getByRole("heading", { name: "Changed in both places" })).toHaveCount(0);
});

test("a deleted list that the provider still holds tasks in offers to delete it there or bring it back", async ({
  context,
  page,
}) => {
  await fixtures(context);
  await page.clock.setFixedTime(new Date("2026-12-17T20:00:00Z"));
  let open = [
    {
      provider: "google",
      kind: "task_list",
      id: "33333333-3333-4333-8333-333333333333",
      title: "Errands",
      reason: "remote_list_not_empty",
      detectedUtc: "2026-12-17T20:00:00Z",
      local: { title: "Errands", deleted: true },
      remote: { title: "Errands", tasks: 2 },
    },
  ];
  const calls: string[] = [];
  await page.route("**/api/planning/sync/status", (route) =>
    route.fulfill({ json: status(open.length) }),
  );
  await page.route("**/api/planning/sync/conflicts", (route) =>
    route.fulfill({ json: { conflicts: open } }),
  );
  await page.route("**/api/planning/sync/conflicts/task_list/*", (route) => {
    const url = new URL(route.request().url());
    calls.push(`${url.pathname.split("/").at(-1)!.slice(0, 2)} ${url.searchParams.get("keep")}`);
    open = [];
    return route.fulfill({ json: true });
  });
  await page.goto("/#/settings/integrations");
  const panel = page.getByRole("region", { name: "Google sync" });
  const card = panel.getByRole("article", { name: "Conflict: Errands" });
  await expect(card).toContainText("Task list");
  await expect(card).toContainText("Google still holds tasks in this list");
  await expect(card).toContainText("Tasks there");
  await expect(card).toContainText("Deleted here");
  await card.getByRole("button", { name: "Bring the list back here" }).click();
  await expect.poll(() => calls.at(-1)).toBe("33 theirs");
  await expect(panel.getByRole("article")).toHaveCount(0);
});

test("provider sync says how many records were not copied because the user is at a limit", async ({
  context,
  page,
}) => {
  await fixtures(context);
  let over = { overLimitTasks: 3, overLimitEvents: 1 };
  await page.route("**/api/planning/sync/status", (route) =>
    route.fulfill({ json: { ...status(0), ...over } }),
  );
  await page.route("**/api/planning/sync/conflicts", (route) =>
    route.fulfill({ json: { conflicts: [] } }),
  );
  await page.goto("/#/settings/integrations");
  const panel = page.getByRole("region", { name: "Google sync" });
  const note = panel.getByRole("status").filter({ hasText: "Not copied from Google" });
  await expect(note).toContainText("3 tasks and 1 event");
  await expect(note).toContainText("Delete some here to make room");
  over = { overLimitTasks: 1, overLimitEvents: 0 };
  await page.reload();
  await expect(
    panel.getByRole("status").filter({ hasText: "Not copied from Google" }),
  ).toContainText("1 task.");
  over = { overLimitTasks: 0, overLimitEvents: 0 };
  await page.reload();
  await expect(panel.getByText("Waiting to be sent")).toBeVisible();
  await expect(panel.getByText("Not copied from Google")).toHaveCount(0);
});
