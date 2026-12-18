import { afterEach, expect, it } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { ApiFailure } from "../src/platform/api";
import { runBatch } from "../src/shared/lib/batch";
import { RowCheck, SelectionBar, useRowSelection } from "../src/shared/ui/selection";
import type { Question } from "../src/shared/types/contracts";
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

it("continues past individual conflicts and never retries writes", async () => {
  const attempts: string[] = [];
  const result = await runBatch(["one", "two", "three"], async (row) => {
    attempts.push(row);
    if (row === "two") throw new ApiFailure(409);
  });
  expect(attempts).toEqual(["one", "two", "three"]);
  expect(result).toEqual({ saved: 2, failed: ["two"], interrupted: false });
});

it.each([new ApiFailure(403), new ApiFailure(429), new ApiFailure(503), new Error("offline")])(
  "stops on shared errors and reports unattempted writes for %s",
  async (error) => {
    const attempts: number[] = [];
    const result = await runBatch([1, 2, 3], async (row) => {
      attempts.push(row);
      if (row === 2) throw error;
    });
    expect(attempts).toEqual([1, 2]);
    expect(result).toEqual({ saved: 1, failed: [2, 3], interrupted: true });
  },
);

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
