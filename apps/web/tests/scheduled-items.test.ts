import { expect, it } from "vitest";
import { createItem } from "../src/domains/planning/items";
import { taskPeriods } from "../src/domains/planning/outlook";
import { isScheduledItem, mergeScheduledItems } from "../src/domains/planning/scheduled-items";
import type { Schema } from "../src/shared/types/contracts";

const today = "2026-12-25";
const task = {
  ...createItem({ id: "art", title: "Studio" }, "2026-12-24", "Check supplies"),
  id: "repeat",
  etag: '"v1"',
  description: "Notes for the earlier task",
  recurrence: "RRULE:FREQ=DAILY",
};
const row: Schema["TaskOccurrenceDto"] = {
  id: task.id,
  listId: task.listId,
  title: task.title,
  scheduledDate: "2026-12-26",
  recurrence: task.recurrence,
};

it("shows each coming date once beside the task and leaves out the past", () => {
  const rows = [
    { ...row, scheduledDate: "2026-12-23" },
    { ...row, scheduledDate: task.dueDate! },
    { ...row, scheduledDate: today },
    row,
    row,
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

it("keeps the task itself on its own date", () => {
  const current = { ...task, dueDate: row.scheduledDate };
  const items = mergeScheduledItems([current], [row], today);
  expect(items).toHaveLength(1);
  expect(items[0]).toBe(current);
  expect(isScheduledItem(items[0])).toBe(false);
});

it("makes a read-only preview of the task's list without copying its notes", () => {
  const preview = mergeScheduledItems([task], [row], today)[1];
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
});

it("ignores invalid dates and tasks that are no longer here", () => {
  const rows = [
    { ...row, id: "gone" },
    { ...row, scheduledDate: "2027-02-29" },
  ];
  expect(mergeScheduledItems([task], rows, today)).toEqual([task]);
});
