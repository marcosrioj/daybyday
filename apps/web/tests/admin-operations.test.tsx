import { afterEach, expect, it } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { RowCheck, SelectionBar, useRowSelection } from "../src/shared/ui/selection";
import type { Item, Question } from "../src/shared/types/contracts";
import { createItem } from "../src/domains/planning/items";
import { taskChanges } from "../src/domains/planning/task-batch";
import { tagChanges } from "../src/domains/questions/bulk-tags";

afterEach(cleanup);

function Table({ scope, rows }: { scope: string; rows: string[] }) {
  const selection = useRowSelection(rows, scope, (id) => id);
  return (
    <>
      <SelectionBar selection={selection} label="Select this page">
        <button>Apply</button>
      </SelectionBar>
      {rows.map((row) => (
        <RowCheck
          key={row}
          label={row}
          checked={selection.has(row)}
          onChange={() => selection.toggle(row)}
        />
      ))}
    </>
  );
}

it("keeps selection on sort, drops stale rows and clears hidden pages", () => {
  const rows = ["one:1", "two:1"];
  const { rerender } = render(<Table scope="first" rows={rows} />);
  const checkbox = (name: string) => screen.getByRole<HTMLInputElement>("checkbox", { name });
  const selectAll = checkbox("Select this page");
  fireEvent.click(checkbox("two:1"));
  expect(selectAll.indeterminate).toBe(true);
  fireEvent.click(selectAll);
  rerender(<Table scope="first" rows={["two:1", "one:1"]} />);
  expect(selectAll.checked).toBe(true);
  rerender(<Table scope="first" rows={["one:2", "two:1"]} />);
  expect(checkbox("one:2").checked).toBe(false);
  expect(checkbox("two:1").checked).toBe(true);
  rerender(<Table scope="second" rows={rows} />);
  rerender(<Table scope="first" rows={rows} />);
  expect(screen.queryByText("Apply")).toBeNull();
  expect(selectAll.indeterminate).toBe(false);
  fireEvent.click(selectAll);
  fireEvent.click(screen.getByRole("button", { name: "Clear selection" }));
  expect(selectAll.checked).toBe(false);
});

it("changes only the selected tasks that the action applies to", () => {
  const task = (title: string, day: string | null, changes: Partial<Item> = {}): Item => ({
    ...createItem({ id: "home", title: "Home" }, day, title),
    ...changes,
  });
  const items = [
    task("open", "2026-12-18"),
    task("done", null, { completed: true, priority: 3 }),
    task("repeating", "2026-12-19", { recurrence: "RRULE:FREQ=DAILY" }),
    task("subtask", "2026-12-18", { parentId: "open" }),
    task("elsewhere", "2026-12-18", { listId: "work" }),
  ];
  const changed = (...options: [Parameters<typeof taskChanges>[1], string]) =>
    taskChanges(items, ...options).map((item) => item.title);
  expect(changed("complete", "")).toEqual(["open", "repeating", "subtask", "elsewhere"]);
  expect(changed("reopen", "")).toEqual(["done"]);
  expect(changed("reschedule", "2026-12-18")).toEqual(["done", "repeating"]);
  // A repeating task keeps its date.
  expect(changed("reschedule", "")).toEqual(["open", "subtask", "elsewhere"]);
  expect(changed("priority", "3")).toEqual(["open", "repeating", "subtask", "elsewhere"]);
  expect(changed("priority", "0")).toEqual(["done"]);
  // A subtask moves with its task.
  expect(changed("move", "work")).toEqual(["open", "done", "repeating"]);
  expect(changed("delete", "")).toHaveLength(items.length);
  // Nothing changes until a priority or a list is chosen.
  expect(changed("priority", "")).toEqual([]);
  expect(changed("move", "")).toEqual([]);
});

it("changes only applicable tags and preserves the reviewed question and answer", () => {
  const original: Question = {
    id: "one",
    question: "Which hours?",
    answer: "Early mornings",
    version: 4,
    source: "mcp",
    tags: ["hours", "work"],
    createdUtc: "2026-12-18T00:00:00Z",
    updatedUtc: "2026-12-18T00:00:00Z",
  };
  const other = { ...original, id: "two", tags: ["hours"] };
  expect(tagChanges([original, other], ["work"], false)).toEqual([
    { item: other, tags: ["hours", "work"] },
  ]);
  expect(tagChanges([original, other], ["work"], true)).toEqual([
    { item: original, tags: ["hours"] },
  ]);
  expect(original.tags).toEqual(["hours", "work"]);
});
