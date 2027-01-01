import { afterEach, expect, it } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { demoActivity } from "../dev/activity";
import type { Activity } from "../src/shared/types/contracts";
import { ActivityDiff } from "../src/domains/activity/activity-diff";
import { changeLines } from "../src/domains/activity/change-lines";

afterEach(cleanup);

it("filters changes before pagination and keeps field values out of the list response", async () => {
  const demo = demoActivity("2026-12-17");
  const response = async (params: string, headers?: Record<string, string>) =>
    (await demo(new Request("https://localhost/api/activity?" + params, { headers }))).json();
  const read = async (params: string): Promise<Activity[]> => (await response(params)).items;
  const everything = await response("changesOnly=true");
  const first = await response("changesOnly=true&offset=3&limit=1");
  // The total counts every matching row, however small the page.
  expect(first).toMatchObject({ total: everything.total, hasMore: everything.total > 4 });
  const page = first.items as Activity[];
  expect(page).toHaveLength(1);
  expect(page[0]).toMatchObject({ action: "task_delete", hasChanges: true, changes: null });
  const [row] = await read("interactionId=" + page[0].id);
  expect(row.changes).toContainEqual({
    field: "Title",
    before: "Pick up the library books",
    after: null,
  });
});

it("omits unchanged lines and keeps old and new line numbers for separate edits", () => {
  expect(changeLines("same\nold\nmiddle\nend", "same\nnew\nextra\nmiddle\nend\n")).toEqual([
    { kind: "removed", number: 2, text: "old" },
    { kind: "added", number: 2, text: "new" },
    { kind: "added", number: 3, text: "extra" },
    { kind: "added", number: 6, text: "" },
  ]);
  expect(changeLines("same\nsame\nnext", "same\nnext")).toEqual([
    { kind: "removed", number: 2, text: "same" },
  ]);
  expect(changeLines(null, "")).toEqual([{ kind: "added", number: 1, text: "" }]);
  expect(changeLines("", null)).toEqual([{ kind: "removed", number: 1, text: "" }]);
});

it("renders untrusted text literally, shows only changes and distinguishes deleted fields", () => {
  const value = "<script>bad()</script>";
  const { container } = render(
    <ActivityDiff
      changes={[
        { field: "Title", before: "Unchanged", after: "Unchanged" },
        { field: "Description", before: value, after: null },
        { field: "Deadline", before: null, after: "2026-12-22" },
        { field: "Notes", before: "[redacted]", after: "[redacted]" },
      ]}
    />,
  );
  expect(screen.queryByText("Title")).toBeNull();
  expect(container.querySelector("script")).toBeNull();
  expect(screen.getByText(value).closest("del")).toBeTruthy();
  expect(screen.getByText("2026-12-22").closest("ins")).toBeTruthy();
  expect(screen.getByText("Removed line 1")).toBeTruthy();
  expect(screen.getByText("Added line 1")).toBeTruthy();
  expect(screen.getByText("Value changed [redacted]")).toBeTruthy();
});

it("keeps the four message decisions separate from the planner edits in the same activity", () => {
  const steps = ["Arrival", "Reply", "Sorting", "Review"];
  const { container } = render(
    <ActivityDiff
      changes={[
        { field: "Title", before: "Old task", after: "Updated task" },
        ...steps.map((step) => ({
          field: "Message · " + step,
          before: null,
          after:
            step === "Sorting"
              ? "OpenAI · created\nModel · sample-model\nPrompt · synthetic_v1"
              : "Rule · skipped",
        })),
      ]}
    />,
  );
  const processing = screen.getByRole("region", { name: "Message processing" });
  expect(Array.from(processing.querySelectorAll("strong"), (el) => el.textContent)).toEqual(steps);
  expect(processing.textContent).toContain("Model · sample-model");
  expect(container.querySelectorAll("ins, del")).toHaveLength(2);
  expect(screen.getByText("Updated task").closest("ins")).toBeTruthy();
});

it("bounds the diff and the initial render for long text", () => {
  const body = "x\n".repeat(8000);
  expect(changeLines(body + "old", body + "new")).toEqual([
    { kind: "removed", number: 8001, text: "old" },
    { kind: "added", number: 8001, text: "new" },
  ]);
  const { container } = render(
    <ActivityDiff changes={[{ field: "Description", before: body, after: null }]} />,
  );
  expect(container.querySelectorAll("del")).toHaveLength(80);
  fireEvent.click(screen.getByRole("button", { name: "Show 80 more" }));
  expect(container.querySelectorAll("del")).toHaveLength(160);
});
