import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { FormattedText } from "../src/shared/ui/formatted-text";
import { changeTable, type TableBlock } from "../src/shared/lib/reading-table";
import { delimitedRows } from "../src/shared/lib/delimited-text";

afterEach(cleanup);

const table = "| Item | Count |\r\n| --- | ---: |\r\n| **Pens** | 10 |\r\n| Paper | 2 |\r\n";
const button = (name: string) => screen.getByRole("button", { name });
const box = (name: string) => screen.getByRole("textbox", { name });
const editCell = (name: string) => {
  fireEvent.click(button("Edit table"));
  fireEvent.click(button("Edit " + name));
};
const visible = () =>
  within(screen.getByRole("table"))
    .getAllByRole("row")
    .slice(1)
    .map((row) => (row as HTMLTableRowElement).cells[0].textContent);

it("checks the original row behind a sort and filter and undoes that exact edit", async () => {
  const original = [
    "- [x] Book the room",
    "",
    "| Supply | Ready |",
    "| --- | :---: |",
    "| Tape |  [X]  |",
    "| Card |  - [ ] **Pack** \\| label  |",
  ].join("\r\n");
  const updated = original.replace("[ ]", "[x]");
  const onSave = vi.fn(async () => 2);
  const { rerender } = render(<FormattedText text={original} revision={1} onSave={onSave} />);
  expect(screen.getByText("2 of 3 done")).toBeTruthy();
  fireEvent.click(button("Sort by Supply"));
  fireEvent.change(box("Filter rows"), { target: { value: "card" } });
  const grid = within(screen.getByRole("table"));
  const checkbox = grid.getByRole("checkbox", { name: /Pack/ });
  expect(checkbox.getAttribute("aria-label")).toContain("Ready");
  expect(grid.getByText("Pack").tagName).toBe("STRONG");
  await act(async () => fireEvent.click(checkbox));
  expect(onSave).toHaveBeenCalledExactlyOnceWith(updated, true);
  rerender(<FormattedText text={updated} revision={2} onSave={onSave} />);
  expect(screen.getByText("3 of 3 done")).toBeTruthy();
  expect((grid.getByRole("checkbox", { name: /Pack/ }) as HTMLInputElement).checked).toBe(true);
  fireEvent.change(box("Filter rows"), { target: { value: "" } });
  expect(visible()).toEqual(["Card", "Tape"]);
  await act(async () => fireEvent.click(button("Undo text change")));
  expect(onSave).toHaveBeenLastCalledWith(original, false);
});

it("unchecks a single cell and leaves headers, links, code and escaped markers alone", async () => {
  const original = [
    "| [x] | Ready |",
    "| --- | --- |",
    "| [x](https://example.org/) | [X] |",
    "| `[ ]` | \\[x] |",
    "| [x] | [ ] |",
  ].join("\n");
  const onSave = vi.fn(async () => false);
  render(<FormattedText text={original} onSave={onSave} />);
  expect(screen.getAllByRole("checkbox", { name: /row \d$/ })).toHaveLength(3);
  expect(screen.getByRole("link").getAttribute("href")).toContain("example.org");
  const first = screen.getByRole("checkbox", { name: "Ready, row 1" }) as HTMLInputElement;
  await act(async () => fireEvent.click(first));
  expect(onSave).toHaveBeenCalledExactlyOnceWith(original.replace("[X]", "[ ]"), false);
  expect(first.checked).toBe(true);
  expect(screen.queryByRole("button", { name: "Undo text change" })).toBeNull();
});

it("locks table checks while read-only, waiting or editing a cell", () => {
  const text = "Item | Ready\n--- | ---\nPaper | [ ]";
  const onSave = vi.fn(async () => true);
  const { rerender } = render(<FormattedText text={text} />);
  const checkbox = () => screen.getByRole("checkbox") as HTMLInputElement;
  expect(checkbox().disabled).toBe(true);
  rerender(<FormattedText text={text} onSave={onSave} busy />);
  expect(checkbox().getAttribute("aria-disabled")).toBe("true");
  fireEvent.click(checkbox());
  expect(checkbox().checked).toBe(false);
  rerender(<FormattedText text={text} onSave={onSave} />);
  expect(checkbox().hasAttribute("aria-disabled")).toBe(false);
  expect(checkbox().disabled).toBe(false);
  editCell("Item, row 1");
  expect(checkbox().disabled).toBe(true);
  expect(onSave).not.toHaveBeenCalled();
});

it.each([
  ["csv", ","],
  ["tsv", "\t"],
])(
  "toggles a quoted %s check without rewriting other fields or code",
  async (format, separator) => {
    const original = [
      "~~~text",
      "Paper, [ ]",
      "~~~",
      "",
      "~~~" + format,
      "Item" + separator + "Ready",
      "Paper" + separator + '" [ ] Pack ""now"""',
      "Tape" + separator + "[x]",
      "~~~",
    ].join("\r\n");
    const onSave = vi.fn(async () => true);
    render(<FormattedText text={original} onSave={onSave} />);
    expect(screen.getByText("1 of 2 done")).toBeTruthy();
    await act(async () => fireEvent.click(screen.getAllByRole("checkbox")[0]));
    expect(onSave).toHaveBeenCalledExactlyOnceWith(original.replace("[ ] Pack", "[x] Pack"), true);
  },
);

it("sorts numerically and filters on screen, including on a read-only table", () => {
  render(<FormattedText text={table} />);
  const sort = button("Sort by Count");
  fireEvent.click(sort);
  expect(visible()).toEqual(["Paper", "Pens"]);
  expect(sort.closest("th")?.getAttribute("aria-sort")).toBe("ascending");
  fireEvent.click(sort);
  expect(sort.closest("th")?.getAttribute("aria-sort")).toBe("descending");
  fireEvent.click(sort);
  expect(sort.closest("th")?.hasAttribute("aria-sort")).toBe(false);
  fireEvent.change(box("Filter rows"), { target: { value: "peNs" } });
  expect(visible()).toEqual(["Pens"]);
  expect(screen.queryByRole("button", { name: /Add row|Edit table|Save order/ })).toBeNull();
  expect(screen.getAllByRole("textbox")).toHaveLength(1);
});

it("saves the full sorted order only on request and preserves Markdown and CRLF", async () => {
  const onSave = vi.fn(async () => true);
  const before = "## Stock\r\n\r\n";
  const after = "\r\n**End**";
  render(<FormattedText text={before + table + after} onSave={onSave} />);
  fireEvent.click(button("Sort by Count"));
  fireEvent.change(box("Filter rows"), { target: { value: "Paper" } });
  expect(button("Save order").hasAttribute("disabled")).toBe(true);
  fireEvent.change(box("Filter rows"), { target: { value: "" } });
  expect(onSave).not.toHaveBeenCalled();
  await act(async () => fireEvent.click(button("Save order")));
  expect(onSave).toHaveBeenCalledExactlyOnceWith(
    before + "| Item | Count |\r\n| --- | ---: |\r\n| Paper | 2 |\r\n| **Pens** | 10 |\r\n" + after,
    false,
  );
});

it("edits only the original cell behind a filtered sort and escapes a pipe", async () => {
  const onSave = vi.fn(async () => true);
  render(<FormattedText text={table} onSave={onSave} />);
  fireEvent.click(button("Sort by Count"));
  fireEvent.change(box("Filter rows"), { target: { value: "paper" } });
  editCell("Item, row 2");
  const editor = box("Item, row 2");
  fireEvent.change(editor, { target: { value: "**Blue** | green" } });
  expect(editor.closest("[data-unsaved]")).toBeTruthy();
  await act(async () => fireEvent.keyDown(editor, { key: "Enter" }));
  expect(onSave).toHaveBeenCalledExactlyOnceWith(
    table.replace("Paper", "**Blue** \\| green"),
    false,
  );
});

it("adds and removes rows with explicit choices and leaves unrelated table blocks intact", async () => {
  const onSave = vi.fn(async () => true);
  const original = table + "\r\n" + table;
  render(<FormattedText text={original} onSave={onSave} />);
  fireEvent.click(screen.getAllByRole("button", { name: "Add row" })[1]);
  fireEvent.change(box("Item"), { target: { value: "Glue" } });
  fireEvent.change(box("Count"), { target: { value: "4" } });
  await act(async () => fireEvent.click(button("Save row")));
  expect(onSave).toHaveBeenCalledExactlyOnceWith(original + "| Glue | 4 |\r\n", false);
  fireEvent.click(screen.getAllByRole("button", { name: "Edit table" })[0]);
  fireEvent.click(button("Remove row 1"));
  fireEvent.click(button("Cancel"));
  expect(onSave).toHaveBeenCalledTimes(1);
  fireEvent.click(button("Remove row 1"));
  await act(async () => fireEvent.click(button("Confirm removal")));
  expect(onSave).toHaveBeenLastCalledWith(original.replace("| **Pens** | 10 |\r\n", ""), false);
});

it("saves a fenced CSV cell on blur, retaining quotations and line endings", async () => {
  const original = '~~~csv\r\nItem,Count\r\n"Red, blue",01\r\n"Paper\r\nroll",02\r\n~~~';
  const onSave = vi.fn(async () => true);
  render(<FormattedText text={original} onSave={onSave} />);
  fireEvent.click(button("Edit table"));
  fireEvent.click(button("Edit Item, row 1"));
  const editor = box("Item, row 1");
  fireEvent.change(editor, { target: { value: 'Blue, 1" thick' } });
  await act(async () => fireEvent.blur(editor));
  expect(onSave).toHaveBeenCalledExactlyOnceWith(
    original.replace("Red, blue", 'Blue, 1"" thick'),
    false,
  );
});

it("retains a failed edit, allows escape and prevents a stale row save", async () => {
  const onSave = vi.fn(async () => false);
  const original = "Item\tCount\nPaper\t2\nCup\t3";
  const { rerender } = render(<FormattedText text={original} onSave={onSave} />);
  editCell("Item, row 1");
  const editor = box("Item, row 1");
  fireEvent.change(editor, { target: { value: "Roll\tred" } });
  await act(async () => fireEvent.click(button("Save cell")));
  expect(onSave).toHaveBeenCalledExactlyOnceWith(original.replace("Paper", '"Roll\tred"'), false);
  expect(box("Item, row 1")).toBe(editor);
  fireEvent.keyDown(editor, { key: "Escape" });
  expect(button("Remove row 1").hasAttribute("disabled")).toBe(true);
  fireEvent.click(button("Edit Item, row 1"));
  fireEvent.change(box("Item, row 1"), { target: { value: "Draft" } });
  rerender(<FormattedText text={original.replace("Paper", "Changed")} onSave={onSave} />);
  expect(screen.getByRole("alert").textContent).toContain("Draft");
  fireEvent.click(button("Discard draft"));
  expect(screen.queryByRole("alert")).toBeNull();
  expect(onSave).toHaveBeenCalledTimes(1);
});

it("rejects invalid permutations, broken pasted data and a premature closing fence", () => {
  const source = "Item,Count\na,1\nb,2";
  const block: TableBlock = { source, format: "csv", pasted: true, values: delimitedRows(source)! };
  expect(changeTable(block, { kind: "order", rows: [1, 1] })).toBeNull();
  expect(changeTable(block, { kind: "order", rows: [2] })).toBeNull();
  expect(changeTable(block, { kind: "remove", row: 0 })).toBeNull();
  expect(changeTable(block, { kind: "remove", row: 1 })).toBeNull();
  expect(changeTable(block, { kind: "cell", row: 1, column: 0, value: "[1]" })).toBeNull();
  expect(
    changeTable(
      { ...block, pasted: false },
      { kind: "cell", row: 1, column: 0, value: "abc\n~~~\nxyz" },
    ),
  ).toBeNull();
});

it("edits a date within a cell without saving while moving between its controls", async () => {
  const original = "Item | Date\n--- | ---\nPaper | Ready by 2026-12-21";
  const onSave = vi.fn(async () => true);
  render(<FormattedText text={original} onSave={onSave} />);
  editCell("Date, row 1");
  const editor = box("Date, row 1");
  const date = screen.getByLabelText("Change date");
  expect(date.getAttribute("type")).toBe("date");
  fireEvent.blur(editor, { relatedTarget: date });
  fireEvent.change(date, { target: { value: "2026-12-22" } });
  fireEvent.blur(date, { relatedTarget: editor });
  expect(onSave).not.toHaveBeenCalled();
  await act(async () => fireEvent.keyDown(editor, { key: "Enter" }));
  expect(onSave).toHaveBeenCalledExactlyOnceWith(
    original.replace("2026-12-21", "2026-12-22"),
    false,
  );
});

it("preserves local time and seconds in CSV without replaying a declined date change", async () => {
  const original = "~~~csv\nTask,Time\nReview,2026-12-21 14:05:03\n~~~";
  const onSave = vi.fn(async () => false);
  render(<FormattedText text={original} onSave={onSave} />);
  editCell("Time, row 1");
  const date = screen.getByLabelText("Change date");
  expect(date.getAttribute("type")).toBe("datetime-local");
  fireEvent.change(date, { target: { value: "2026-12-22T13:02" } });
  await act(async () => fireEvent.keyDown(date, { key: "Enter" }));
  await act(async () => fireEvent.blur(date));
  expect(onSave).toHaveBeenCalledExactlyOnceWith(
    original.replace("2026-12-21 14:05:03", "2026-12-22 13:02:00"),
    false,
  );
});

it("preserves omitted cells on other rows and handles clearing an edge cell", () => {
  const block: TableBlock = {
    source: "A|B\n---|---\nOne\nTwo|Second",
    format: "markdown",
    values: [
      ["A", "B"],
      ["One", ""],
      ["Two", "Second"],
    ],
  };
  expect(changeTable(block, { kind: "cell", row: 1, column: 1, value: "First" })).toBe(
    block.source.replace("One", "One|First"),
  );
  expect(changeTable(block, { kind: "cell", row: 2, column: 0, value: "" })).toBe(
    block.source.replace("Two", "|"),
  );
});

it("compares the displayed Markdown labels and keeps link targets intact on save", async () => {
  const header = "**Item** | Count\n--- | ---\n";
  const first = "[**Zinc**](https://example.invalid/metal) | 1";
  const second = "Apple | 2";
  const onSave = vi.fn(async () => true);
  render(<FormattedText text={header + first + "\n" + second} onSave={onSave} />);
  fireEvent.click(button("Sort by Item"));
  expect(visible()).toEqual(["Apple", "Zinc"]);
  fireEvent.change(box("Filter rows"), { target: { value: "metal" } });
  expect(visible()).toEqual([]);
  fireEvent.change(box("Filter rows"), { target: { value: "" } });
  await act(async () => fireEvent.click(button("Save order")));
  expect(onSave).toHaveBeenCalledExactlyOnceWith(header + second + "\n" + first, false);
});

it("quotes a pasted CSV value with spaces to keep it recognizable as data", () => {
  const source = "Task,Status\nWrite,Done\nReview,Open";
  const block: TableBlock = { source, format: "csv", values: delimitedRows(source)!, pasted: true };
  expect(changeTable(block, { kind: "cell", row: 1, column: 0, value: "Draft report" })).toBe(
    source.replace("Write", '"Draft report"'),
  );
});

it("checks and edits a table that is longer than 16,384 characters", async () => {
  const rows = Array.from(
    { length: 240 },
    (_, index) => `| Item ${index + 1} | [ ] | ${"A longer note. ".repeat(5)}|`,
  );
  const text = ["| Item | Ready | Note |", "| --- | --- | --- |", ...rows].join("\n");
  expect(text.length).toBeGreaterThan(16_384);
  const onSave = vi.fn(async () => true);
  render(<FormattedText text={text} onSave={onSave} />);
  await act(async () => fireEvent.click(screen.getByRole("checkbox", { name: "Ready, row 200" })));
  expect(onSave).toHaveBeenLastCalledWith(
    text.replace("| Item 200 | [ ]", "| Item 200 | [x]"),
    false,
  );
  editCell("Item, row 200");
  fireEvent.change(box("Item, row 200"), { target: { value: "Rope" } });
  await act(async () => fireEvent.click(button("Save cell")));
  expect(onSave).toHaveBeenLastCalledWith(text.replace("Item 200", "Rope"), false);
});

it("checks a column from its heading, limited to the rows that a filter shows", async () => {
  const text = [
    "| Item | Packed | Returned |",
    "| --- | :---: | --- |",
    "| Tent | [ ] | [x] |",
    "| Stove | [X] | [ ] |",
    "| Lamp | [ ] |",
    "| Oil | later | [ ] |",
  ].join("\r\n");
  const onSave = vi.fn(async () => true);
  const { rerender } = render(<FormattedText text={text} onSave={onSave} />);
  const all = (name = "Packed") =>
    screen.getByRole("checkbox", { name: "Check all in " + name }) as HTMLInputElement;
  expect(screen.queryByRole("checkbox", { name: "Check all in Item" })).toBeNull();
  expect([all().checked, all().indeterminate]).toEqual([false, true]);

  await act(async () => fireEvent.click(all()));
  const packed = text.replace("Tent | [ ]", "Tent | [x]").replace("Lamp | [ ]", "Lamp | [x]");
  expect(onSave).toHaveBeenLastCalledWith(packed, false);

  rerender(<FormattedText text={packed} onSave={onSave} />);
  expect([all().checked, all().indeterminate]).toEqual([true, false]);
  await act(async () => fireEvent.click(all()));
  expect(onSave).toHaveBeenLastCalledWith(
    packed
      .replace("Tent | [x]", "Tent | [ ]")
      .replace("[X]", "[ ]")
      .replace("Lamp | [x]", "Lamp | [ ]"),
    false,
  );

  fireEvent.change(box("Filter rows"), { target: { value: "oil" } });
  expect(all().disabled).toBe(true);
  expect(all("Returned").checked).toBe(false);
  await act(async () => fireEvent.click(all("Returned")));
  expect(onSave).toHaveBeenLastCalledWith(packed.replace("later | [ ]", "later | [x]"), false);
  expect(onSave).toHaveBeenCalledTimes(3);
});

it("keeps the rows of a sorted table in place while their checks change", async () => {
  const text = "Item | Ready\n--- | ---\nTent | [x]\nStove | [ ]\nLamp | [ ]";
  const onSave = vi.fn(async () => true);
  const { rerender } = render(<FormattedText text={text} onSave={onSave} />);
  fireEvent.click(button("Sort by Ready"));
  expect(visible()).toEqual(["Stove", "Lamp", "Tent"]);
  await act(async () => fireEvent.click(screen.getByRole("checkbox", { name: "Ready, row 2" })));
  const next = text.replace("Stove | [ ]", "Stove | [x]");
  expect(onSave).toHaveBeenLastCalledWith(next, false);
  rerender(<FormattedText text={next} onSave={onSave} />);
  expect(visible()).toEqual(["Stove", "Lamp", "Tent"]);
  fireEvent.click(button("Sort by Ready"));
  expect(visible()).toEqual(["Tent", "Stove", "Lamp"]);
  // A click on the box of the heading must not sort the column.
  await act(async () =>
    fireEvent.click(screen.getByRole("checkbox", { name: "Check all in Ready" })),
  );
  expect(visible()).toEqual(["Tent", "Stove", "Lamp"]);
});
