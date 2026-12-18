import { expect, it } from "vitest";
import { createItem } from "../src/domains/planning/items";
import { taskPeriods } from "../src/domains/planning/outlook";
import { isScheduledItem, mergeScheduledItems } from "../src/domains/planning/scheduled-items";
import { matchingTask } from "../src/domains/planning/task-schedules";
import type { Schema } from "../src/shared/types/contracts";

const today = "2026-12-25";
const task = {
  ...createItem({ id: "art", title: "Studio" }, "2026-12-24", "Check supplies"),
  id: "ordinary",
  etag: '"v1"',
  webLink: "https://tasks.google.com/task/art-A_1",
  description: "Notes for the earlier task",
};
const row: Schema["GoogleTaskOccurrenceDto"] = {
  id: "mcp/repeat",
  title: task.title,
  scheduledDate: "2026-12-26",
  completed: false,
  recurrence: "Every day",
  webLink: task.webLink,
  readOnly: true,
  updatedUtc: null,
  nextDate: "2026-12-27",
  countLimited: false,
};

it("groups each open date Google returned once and never extrapolates the next date", () => {
  const rows = [
    { ...row, scheduledDate: "2026-12-23" },
    { ...row, scheduledDate: today },
    row,
    { ...row, id: "mcp/duplicate" },
    { ...row, scheduledDate: "2026-12-28", completed: true },
    { ...row, scheduledDate: "2027-01-01" },
    { ...row, scheduledDate: "2027-01-02" },
  ];
  const merged = mergeScheduledItems([task], rows, today);
  const periods = taskPeriods(merged, today);
  const dates = (key: string) => periods.find((p) => p.key === key)?.items.map((t) => t.dueDate);
  expect(dates("overdue")).toEqual([task.dueDate]);
  expect(dates("today")).toEqual([today]);
  expect(dates("next")).toEqual(["2026-12-26", "2027-01-01"]);
  expect(dates("future")).toEqual(["2026-12-26", "2027-01-01", "2027-01-02"]);
  expect(new Set(merged.map((item) => item.id)).size).toBe(merged.length);
});

it("keeps the original task and its deadline when Google returns the same linked date", () => {
  const earlier = { ...task, dueDate: row.scheduledDate, deadline: today };
  const items = mergeScheduledItems([earlier], [row], today);
  expect(items).toHaveLength(1);
  expect(items[0]).toBe(earlier);
  expect(isScheduledItem(items[0])).toBe(false);
  expect(taskPeriods(items, today).find((p) => p.key === "next")?.items).toEqual([]);
  const completed = { ...earlier, completed: true };
  expect(mergeScheduledItems([completed], [row], today)).toEqual([completed]);
});

it("uses a known list for a preview without copying notes or giving it write access", () => {
  const items = mergeScheduledItems([task], [row], today);
  const preview = items[1];
  expect(isScheduledItem(preview)).toBe(true);
  expect(preview).toMatchObject({
    listId: task.listId,
    listName: task.listName,
    dueDate: row.scheduledDate,
    readOnly: true,
    etag: "",
    description: "",
    occurrence: row,
  });
  expect(preview.id).toMatch(/^mcp\//);
  expect(matchingTask(row, [row], items)).toBeUndefined();
});

it("keeps distinct links with identical titles and avoids guessing an unknown or ambiguous list", () => {
  const other = { ...task, listId: "home", listName: "Home", id: "different" };
  const separate = { ...row, id: "mcp/other", webLink: "https://tasks.google.com/task/art-a_1" };
  const previews = mergeScheduledItems([task, other], [row, separate], today).filter(
    isScheduledItem,
  );
  expect(previews.map((item) => item.webLink)).toEqual([row.webLink, separate.webLink]);
  for (const item of previews) {
    expect(item.listId).toBe("");
    expect(item.listName).toBe("Google Tasks");
  }
});

it("ignores invalid dates and links that cannot identify a Google task", () => {
  const rows = [
    null,
    "https://tasks.google.com/",
    "https://tasks.google.com/task/one/two",
    "https://tasks.google.com/task/one?other=two",
    "https://tasks.google.com.example.invalid/task/one",
  ].map((webLink) => ({ ...row, webLink }));
  rows.push({ ...row, scheduledDate: "2027-02-29" });
  expect(mergeScheduledItems([task], rows, today)).toEqual([task]);
});
