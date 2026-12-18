import { expect, it } from "vitest";
import { createItem } from "../src/domains/planning/items";
import { matchingTask } from "../src/domains/planning/task-schedules";

const day = "2026-12-17";
const item = {
  ...createItem({ id: "list", title: "Studio" }, day, "Check supplies"),
  id: "task",
  etag: '"v1"',
  webLink: "https://tasks.google.com/task/one",
};
const row = {
  id: "mcp/one",
  scheduledDate: day,
  title: item.title,
  completed: false,
  webLink: item.webLink,
  readOnly: true,
  recurrence: "Every week",
  countLimited: false,
  nextDate: "2026-12-24",
  updatedUtc: null,
};

it("only links one editable record to one schedule on the same day", () => {
  expect(matchingTask(row, [row], [item])).toBe(item);
  expect(matchingTask(row, [row, { ...row, id: "mcp/two" }], [item])).toBeUndefined();
  expect(matchingTask(row, [row], [item, { ...item, listId: "other" }])).toBeUndefined();
  for (const changes of [
    { dueDate: "2026-12-24" },
    { readOnly: true },
    { completed: true },
    { title: "Renamed" },
    { id: "mcp/one" },
    { listId: "" },
    { etag: "" },
    { webLink: null },
  ])
    expect(matchingTask(row, [row], [{ ...item, ...changes }])).toBeUndefined();
});

it("never links records by title, a generic URL or an ID shared by different APIs", () => {
  for (const webLink of ["https://tasks.google.com/", "https://example.invalid/task/one", null]) {
    const sample = { ...row, id: item.id, webLink };
    expect(matchingTask(sample, [sample], [{ ...item, webLink }])).toBeUndefined();
  }
});
