import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { dateRanges, replaceDateValue } from "../src/shared/lib/reading-date";
import { FormattedText } from "../src/shared/ui/formatted-text";

afterEach(cleanup);

const button = (name: string) => screen.getByRole("button", { name });
const change = (element: HTMLElement, value: string) =>
  fireEvent.change(element, { target: { value } });

it("preserves neighbouring fields and separators when editing a calendar date", async () => {
  const text = "## Review\r\n\r\nStart = 2028-02-29\r\nRoom: Cedar **Hall**\nEnd: 2028-02-29";
  const onSave = vi.fn(async () => true);
  render(<FormattedText text={text} onSave={onSave} />);
  fireEvent.click(button("Edit Start"));
  const picker = screen.getByLabelText("Change date");
  expect(picker.getAttribute("type")).toBe("date");
  change(picker, "2028-03-05");
  fireEvent.click(button("Save changes"));
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith(text.replace("2028-02-29", "2028-03-05"), false),
  );
});

it("updates only the selected local timestamp and keeps offset timestamps literal", async () => {
  const text = "From 2026-12-20 to 2026-12-21 15:30:00. Reference 2026-12-21T15:30:00Z.";
  const onSave = vi.fn(async () => true);
  render(<FormattedText text={text} onSave={onSave} />);
  fireEvent.click(button("Edit answer"));
  change(screen.getByLabelText("Select date to edit"), "1");
  const picker = screen.getByLabelText("Change date");
  expect(picker.getAttribute("type")).toBe("datetime-local");
  change(picker, "2027-01-02T10:30");
  fireEvent.click(button("Save changes"));
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith(
      text.replace("2026-12-21 15:30", "2027-01-02 10:30"),
      false,
    ),
  );
  expect(dateRanges("2026-02-29 17:25 2026-01-01T10:00:00-07:00")).toHaveLength(0);
  expect(replaceDateValue("2026-01-01", "")).toBe("2026-01-01");
});

it("marks only a real transition to 100%, ties undo to the new revision and never replays it", async () => {
  const text = "## Plan\n\n- [x] A\n- [ ] B";
  const updated = text.replace("[ ]", "[x]");
  const onSave = vi.fn(async () => 2);
  const { rerender } = render(<FormattedText text={text} onSave={onSave} revision={1} />);
  expect(screen.getByRole("progressbar").getAttribute("value")).toBe("1");
  fireEvent.click(button("Collapse Plan"));
  expect(screen.queryByRole("checkbox")).toBeNull();
  fireEvent.click(button("Expand Plan"));
  expect(onSave).not.toHaveBeenCalled();
  fireEvent.click(screen.getByRole("checkbox", { name: "B" }));
  await waitFor(() => expect(onSave).toHaveBeenCalledExactlyOnceWith(updated, true));
  rerender(<FormattedText text={updated} onSave={onSave} revision={2} />);
  expect(screen.getByText("100%")).toBeTruthy();
  fireEvent.click(button("Undo text change"));
  await waitFor(() => expect(onSave).toHaveBeenLastCalledWith(text, false));
  expect(screen.queryByText("Undo text change")).toBeNull();
});

it("never undoes a stale revision, even if another client kept the same text", async () => {
  const onSave = vi.fn(async () => '"v2"');
  const { rerender } = render(<FormattedText text="- [ ] Go" onSave={onSave} revision={'"v1"'} />);
  fireEvent.click(screen.getByRole("checkbox"));
  await waitFor(() => expect(onSave).toHaveBeenCalledOnce());
  rerender(<FormattedText text="- [x] Go" onSave={onSave} revision={'"v3"'} />);
  expect(screen.queryByText("Undo text change")).toBeNull();
});

it("edits the second repeated key without touching large numbers, other JSON or prose", async () => {
  const raw = '{"ref":9007199254740993,"ref":2,"price":42.50}';
  const text = "Before " + raw + " after\r\n\r\n~~~json\r\n" + raw + "\r\n~~~";
  const onSave = vi.fn(async () => true);
  render(<FormattedText text={text} onSave={onSave} />);
  fireEvent.click(screen.getAllByRole("button", { name: "Edit JSON" })[1]);
  change(screen.getByLabelText("Select JSON value"), "1");
  const input = screen.getByRole("textbox", { name: "JSON" }) as HTMLTextAreaElement;
  expect(input.value.slice(input.selectionStart, input.selectionEnd)).toBe("2");
  change(input, '{"ref":}');
  expect(screen.getByRole("alert").textContent).toMatch(/valid JSON/);
  fireEvent.click(button("Save changes"));
  expect(onSave).not.toHaveBeenCalled();
  const next = raw.replace('":2', '":3');
  change(input, next);
  fireEvent.click(button("Save changes"));
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith(text.replace(raw + "\r", next + "\r"), false),
  );
});

it("keeps a failed or oversized edit available to correct and does not run links", async () => {
  const onSave = vi.fn(async () => false);
  render(<FormattedText text="**Paper**" maxLength={12} onSave={onSave} />);
  fireEvent.click(button("Edit paragraph"));
  const input = screen.getByRole("textbox");
  change(input, "A long replacement");
  fireEvent.click(button("Save changes"));
  expect(screen.getByRole("alert").textContent).toContain("12 characters");
  expect(onSave).not.toHaveBeenCalled();
  change(input, "**Book**");
  fireEvent.keyDown(input, { key: "Enter", ctrlKey: true });
  await waitFor(() => expect(onSave).toHaveBeenCalledExactlyOnceWith("**Book**", false));
  expect(screen.queryByText("Undo text change")).toBeNull();
  fireEvent.keyDown(input, { key: "Escape" });
  expect(screen.getByText("Paper")).toBeTruthy();
});

it("opens an editor from its pencil only, so a double click still selects text", () => {
  const text =
    'Some prose\n\nRoom: Cedar\nSeat: B4\n\n- One\n- Two\n\n~~~\nlet a = 1;\n~~~\n\n{"count": 2}\n\n' +
    "Item | Cost\n--- | ---\nTape | 5";
  render(<FormattedText text={text} onSave={vi.fn(async () => true)} />);
  for (const shown of ["Some prose", "Cedar", "One", "let a = 1;", '"count"', "Tape"]) {
    fireEvent.doubleClick(screen.getByText(shown));
    expect(screen.queryByRole("button", { name: /^(Save changes|Save cell)$/ })).toBeNull();
  }
  fireEvent.click(button("Edit Room"));
  expect((screen.getByRole("textbox", { name: "Room" }) as HTMLTextAreaElement).value).toBe(
    "Cedar",
  );
});

it("only allows local interactions on read-only descriptions", () => {
  const text = "## Workshop\n\n- [ ] Save\n\nName | Cost\n--- | ---\nTape | 5\nPen | 2";
  render(<FormattedText text={text} />);
  fireEvent.click(button("Sort by Cost"));
  expect(screen.getAllByRole("row")[1].textContent).toContain("Pen");
  expect(screen.queryByText("Save order")).toBeNull();
  expect(screen.queryByText("Add row")).toBeNull();
  expect((screen.getByRole("checkbox") as HTMLInputElement).disabled).toBe(true);
  expect(screen.queryByRole("switch")).toBeNull();
});

it("keeps drafts bound to their original revision when the same value moves", () => {
  const onSave = vi.fn(async () => true);
  const { rerender } = render(
    <FormattedText text={"Room: A\nSeat: A"} onSave={onSave} revision={1} />,
  );
  fireEvent.click(button("Edit Room"));
  change(screen.getByRole("textbox"), "B");
  rerender(<FormattedText text={"Seat: A\nRoom: A"} onSave={onSave} revision={2} />);
  expect(screen.getByRole("alert").textContent).toContain("changed");
  fireEvent.click(button("Save changes"));
  expect(onSave).not.toHaveBeenCalled();
});

it("preserves unsaved edits if the user declines undoing a text change", async () => {
  const onSave = vi.fn(async () => 2);
  const { rerender } = render(<FormattedText text="- [ ] Paper" onSave={onSave} revision={1} />);
  fireEvent.click(screen.getByRole("checkbox"));
  await waitFor(() => expect(onSave).toHaveBeenCalledOnce());
  rerender(<FormattedText text="- [x] Paper" onSave={onSave} revision={2} />);
  fireEvent.click(button("Edit list item 1"));
  change(screen.getByRole("textbox"), "More paper");
  const confirm = vi.spyOn(window, "confirm").mockReturnValue(false);
  try {
    fireEvent.click(button("Undo text change"));
    expect(confirm).toHaveBeenCalledOnce();
    expect(onSave).toHaveBeenCalledOnce();
    expect(screen.getByDisplayValue("More paper")).toBeTruthy();
  } finally {
    confirm.mockRestore();
  }
});

it("keeps quote prefixes and original line endings when checking an item", async () => {
  const text = "> - [x] Paper\r\n> - [ ] Tape\r\n\r\nMore text.";
  const onSave = vi.fn(async () => true);
  render(<FormattedText text={text} onSave={onSave} />);
  fireEvent.click(screen.getByRole("checkbox", { name: "Tape" }));
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith(text.replace("[ ]", "[x]"), true),
  );
});

it("keeps progress below 100% as long as a check remains", () => {
  const text = "- [x] Step\n".repeat(199) + "- [ ] Last";
  render(<FormattedText text={text} />);
  expect(screen.getByText("199 of 200 done")).toBeTruthy();
  expect(screen.queryByText("100%")).toBeNull();
});

it("never offers to edit just the date portion of a timestamp with an explicit zone", () => {
  expect(dateRanges("2026-12-21 09:00-07:00 and 2026-12-21 09:00:00Z")).toHaveLength(0);
});
