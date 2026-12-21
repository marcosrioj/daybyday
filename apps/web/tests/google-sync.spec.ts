import { expect, test } from "@playwright/test";
import { fixtures } from "./fixtures";

const status = (conflict: number) => ({
  googleConnected: true,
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
  lastError: "google_tasks_unavailable",
  lastPullUtc: "2026-12-17T19:55:00Z",
});

const conflict = (id: string, google: unknown) => ({
  kind: "task",
  id,
  title: "Quarterly report",
  reason: google == null ? "google_task_missing" : "changed_both_sides",
  detectedUtc: "2026-12-17T20:00:00Z",
  local: { title: "Quarterly report, my edit", description: "Written here", completed: false },
  google,
});

test("Google sync shows what waits, runs on demand and lets the owner settle each conflict", async ({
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
  await page.goto("/#/settings/google");
  const panel = page.getByRole("region", { name: "Google sync" });
  await expect(panel.getByText("Sync is on.")).toBeVisible();
  await expect(panel.getByText("Waiting to be sent").locator("..")).toContainText("2");
  await expect(panel.getByText("Retrying after a failure").locator("..")).toContainText(
    "google_tasks_unavailable",
  );
  await expect(panel).toContainText("Google keeps 8,192 characters of a description.");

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
  await expect.poll(() => calls.at(-1)).toBe("11 google");

  // A record that Google deleted offers to keep it here only or delete it too.
  await expect(panel.getByRole("article")).toHaveCount(1);
  const gone = panel.getByRole("article", { name: "Conflict: Quarterly report" });
  await expect(gone).toContainText("Deleted in Google");
  await expect(gone).toContainText("Google no longer has this record");
  await gone.getByRole("button", { name: "Keep it here only" }).click();
  await expect.poll(() => calls.at(-1)).toBe("22 mine");
  await expect(panel.getByRole("heading", { name: "Changed in both places" })).toHaveCount(0);
});
