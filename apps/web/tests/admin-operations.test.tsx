import { afterEach, expect, it } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { createDemo } from "../dev/demo";
import { ApiFailure } from "../src/platform/api";
import { runBatch } from "../src/shared/lib/batch";
import { RowCheck, SelectionBar, useRowSelection } from "../src/shared/ui/selection";
import type { Question, Routine } from "../src/shared/types/contracts";
import { tagChanges } from "../src/domains/questions/bulk-tags";
import { bySchedule, scheduleLabel } from "../src/domains/automation/schedule";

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

it("shows common schedules without interpreting custom cron fields", () => {
  expect(scheduleLabel("0 8 * * 1-5")).toBe("Monday to Friday · 08:00");
  expect(scheduleLabel("30 9 * * 0")).toBe("Sunday · 09:30");
  expect(scheduleLabel("0 12 1 * *")).toBe("");
});

it("sorts paused schedules last and enforces versions in the local demo", async () => {
  const demo = createDemo("2026-12-18");
  const path = "http://127.0.0.1/api/automation/routines";
  const rows: Routine[] = await (await demo(new Request(path))).json();
  const [active] = rows.reverse().sort(bySchedule);
  expect(active.paused).toBe(false);
  const request = () =>
    new Request(path + "/" + active.id, {
      method: "PUT",
      body: JSON.stringify({ ...active, paused: true }),
    });
  expect((await demo(request())).ok).toBe(true);
  expect((await demo(request())).status).toBe(409);
});

it("previews sample weekdays in the selected zone and cancels only queued demo runs", async () => {
  const demo = createDemo("2026-12-18");
  const path = "http://127.0.0.1/api/automation/";
  const post = (resource: string, body: unknown = {}) =>
    demo(new Request(path + resource, { method: "POST", body: JSON.stringify(body) }));
  const preview = await post("preview", { zone: "America/Vancouver", cron: "30 8 * * 1-5" });
  const times = await preview.json();
  expect(times).toHaveLength(5);
  expect(times[0]).toBe("2026-12-21T16:30:00Z");
  expect((await post("runs/pending/cancel")).ok).toBe(true);
  expect((await post("runs/pending/cancel")).status).toBe(409);
  expect((await post("routines/plan/run", { id: "sample", simulate: true })).ok).toBe(true);
  const records = await (await demo(new Request(path + "runs"))).json();
  expect(records[0]).toMatchObject({ id: "sample", status: "completed" });
});
