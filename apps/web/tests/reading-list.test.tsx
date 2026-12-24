import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { Tokens } from "marked";
import { afterEach, expect, it, vi } from "vitest";
import { descriptionTokens } from "../src/shared/lib/description-tokens";
import { listRows } from "../src/shared/lib/reading-list";
import { FormattedText } from "../src/shared/ui/formatted-text";

afterEach(cleanup);

function show(text: string, success = true) {
  const onSave = vi.fn(async () => success);
  const view = render(<FormattedText text={text} onSave={onSave} />);
  return { ...view, onSave };
}

const button = (name: string) => screen.getByRole("button", { name });

it("refuses to guess when the displayed list and source differ", () => {
  const token = descriptionTokens("- [ ] Paper\n- [x] Chalk")?.[0] as Tokens.List;
  expect(listRows("- [ ] Paper\n- [x] Tape", token)).toBeUndefined();
  expect(listRows("- [ ] Paper\n- [ ] Chalk", token)).toBeUndefined();
});

it("updates only the chosen marker in repeated pasted lines and skips fenced code", async () => {
  const text = "~~~\r\n[ ] Paper\r\n~~~\r\n\r\nPacking list\r\n[ ] Paper\r\n• Tape\n[ ] Paper\r\n";
  const { onSave } = show(text);
  const boxes = screen.getAllByRole("checkbox", { name: "Paper" });
  expect(boxes).toHaveLength(2);
  fireEvent.click(boxes[1]);
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith(text.replace("Tape\n[ ]", "Tape\n[x]"), false),
  );
});

it("checks the final nested step and keeps the parent's indentation", async () => {
  const text = "- [x] Plan\r\n  - [x] One\r\n  - [ ] **Two**\r\n- [x] End";
  const { onSave } = show(text);
  expect(screen.getAllByRole("checkbox")).toHaveLength(4);
  fireEvent.click(screen.getByRole("checkbox", { name: "Two" }));
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith(text.replace("[ ]", "[x]"), true),
  );
});

it("leaves a nested code sample alone when an identical checkbox follows it", async () => {
  const text = "- Parent\n\n  ~~~\n  - [ ] Pencil\n  ~~~\n\n  - [ ] Pencil\n\n- End";
  const { onSave } = show(text);
  fireEvent.click(screen.getByRole("checkbox", { name: "Pencil" }));
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith(
      text.replace("~~~\n\n  - [ ]", "~~~\n\n  - [x]"),
      true,
    ),
  );
});

it("unchecks an uppercase marker in a loose list without rewriting blank lines", async () => {
  const text = "+ [X]  Paper\n  \n+ [ ]  Pencil\n";
  const { onSave } = show(text);
  expect(screen.getAllByRole("checkbox")).toHaveLength(2);
  fireEvent.click(screen.getByRole("checkbox", { name: "Paper" }));
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith(text.replace("[X]", "[ ]"), false),
  );
});

it("keeps ordered positions and moves children with their parent across a digit boundary", async () => {
  const text = "9. Plan\r\n   - [ ] Book the room\r\n10. Review\r\n";
  const { onSave } = show(text);
  fireEvent.click(button("Reorder list item 1"));
  fireEvent.click(button("Move list item 1 down"));
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith(
      "9. Review\r\n10. Plan\r\n    - [ ] Book the room\r\n",
      false,
    ),
  );
});

it("allows arrow keys to move a pasted bullet without changing checklist syntax", async () => {
  const { onSave } = show("[x] Start\r\n• Continue\n[ ] Finish");
  fireEvent.keyDown(button("Reorder list item 2"), { key: "ArrowUp" });
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith("• Continue\r\n[x] Start\n[ ] Finish", false),
  );
});

it("ignores external drops and reorders by dragging within the same list", async () => {
  const { onSave } = show("- One\n- Two\n- Three");
  const dataTransfer = { setData: vi.fn() };
  const target = screen.getByText("Three");
  fireEvent.drop(target, { dataTransfer });
  expect(onSave).not.toHaveBeenCalled();
  fireEvent.dragStart(button("Reorder list item 1"), { dataTransfer });
  fireEvent.dragOver(target, { dataTransfer });
  fireEvent.drop(target, { dataTransfer });
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith("- Two\n- Three\n- One", false),
  );
});

it("edits Markdown with explicit confirmation and keeps a rejected draft", async () => {
  const { onSave } = show("- [ ] **Paper**  \n- [x] Tape", false);
  fireEvent.click(button("Edit list item 1"));
  const field = screen.getByRole("textbox") as HTMLTextAreaElement;
  expect(field.value).toBe("**Paper**");
  fireEvent.change(field, { target: { value: "**Notebooks**" } });
  expect(field.closest("[data-unsaved]")).toBeTruthy();
  fireEvent.keyDown(field, { key: "Enter" });
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith("- [ ] **Notebooks**  \n- [x] Tape", false),
  );
  expect(field.value).toBe("**Notebooks**");
  fireEvent.keyDown(field, { key: "Escape" });
  expect(screen.queryByRole("textbox")).toBeNull();
  expect(onSave).toHaveBeenCalledTimes(1);
});

it("takes the focus back after a save only if nothing else has it", async () => {
  let finish!: (saved: boolean) => void;
  const onSave = vi.fn(() => new Promise<boolean>((resolve) => (finish = resolve)));
  render(<FormattedText text={"Old note\n\n- [ ] Tent\n- [ ] Rope"} onSave={onSave} />);
  const grip = (item: number) => button("Reorder list item " + item);
  const edit = () => {
    fireEvent.click(button("Edit paragraph"));
    fireEvent.change(screen.getByRole("textbox"), { target: { value: "New note" } });
    fireEvent.click(button("Save changes"));
  };
  const move = () => {
    grip(1).focus();
    fireEvent.keyDown(grip(1), { key: "ArrowDown" });
  };
  async function focusAfter(change: () => void, meanwhile?: HTMLElement) {
    change();
    meanwhile?.focus();
    await act(async () => finish(true));
    await act(() => new Promise((resolve) => requestAnimationFrame(() => setTimeout(resolve))));
    return document.activeElement;
  }
  expect(await focusAfter(edit)).toBe(button("Edit paragraph"));
  expect(await focusAfter(move)).toBe(grip(2));
  const rope = screen.getByRole("checkbox", { name: "Rope" });
  expect(await focusAfter(edit, rope)).toBe(rope);
  expect(await focusAfter(move, rope)).toBe(rope);
  expect(onSave).toHaveBeenCalledTimes(4);
});

it("protects a draft if a refresh reorders identical labels", () => {
  const { onSave, rerender } = show("- [ ] Paper\n- [ ] Paper");
  fireEvent.click(button("Edit list item 2"));
  fireEvent.change(screen.getByRole("textbox"), { target: { value: "Notebooks" } });
  rerender(<FormattedText text={"- [x] Paper\n- [ ] Paper"} onSave={onSave} />);
  expect(screen.getByRole("alert").textContent).toMatch(/changed/);
  expect((screen.getByRole("textbox") as HTMLTextAreaElement).value).toBe("Notebooks");
  fireEvent.click(button("Cancel"));
  expect(onSave).not.toHaveBeenCalled();
});

it.each([
  ["a list that a tab indents", "- [x] Pack\n\t- [ ] Tent\n\t- [ ] Rope\n", "Tent"],
  [
    "a table in a list item",
    "- Pack\n\n  | Item | Ready |\n  | --- | --- |\n  | Tent | [ ] |",
    "Ready, row 1",
  ],
  ["a list in a quote in a list item", "1. Pack\r\n\r\n   > - [ ] Tent\r\n\r\n2. Go", "Tent"],
  ["a quote with a line that has no mark", "> - [ ] Tent\nand the pegs", "Tent"],
])("checks %s and keeps every other character", async (_, text, name) => {
  const { onSave } = show(text);
  const boxes = screen.getAllByRole("checkbox") as HTMLInputElement[];
  expect(boxes.some((box) => box.disabled)).toBe(false);
  fireEvent.click(screen.getByRole("checkbox", { name: new RegExp("^" + name) }));
  await waitFor(() =>
    expect(onSave).toHaveBeenCalledExactlyOnceWith(
      text.replace("[ ]", "[x]"),
      text.split("[ ]").length === 2,
    ),
  );
});

it("finds a check among markers in code and prose that are not checks", async () => {
  const text = [
    "Write `[ ]` or [x] by hand.",
    "",
    "- Sample",
    "",
    "\t```",
    "\t- [ ] Tent",
    "\t```",
    "",
    "\t- [ ] Tent",
    "\t- [X] Rope",
    "",
    '{"done": [ ]}',
    "",
    "| Item | Ready |",
    "| --- | --- |",
    "| see [x] | [ ] |",
  ].join("\r\n");
  const { onSave } = show(text);
  expect(screen.getByText("1 of 3 done")).toBeTruthy();
  fireEvent.click(screen.getByRole("checkbox", { name: "Tent" }));
  await waitFor(() =>
    expect(onSave).toHaveBeenLastCalledWith(
      text.replace("```\r\n\r\n\t- [ ]", "```\r\n\r\n\t- [x]"),
      false,
    ),
  );
  fireEvent.click(screen.getByRole("checkbox", { name: "Ready, row 1" }));
  await waitFor(() =>
    expect(onSave).toHaveBeenLastCalledWith(text.replace("| [ ] |", "| [x] |"), false),
  );
});

it("checks a whole text at once and unchecks it again", async () => {
  const text =
    "- [x] Plan\n  - [ ] Book\n\n~~~\n- [ ] sample\n~~~\n\n~~~csv\nItem,Ready\nTent,[ ]\n~~~\n\n> - [ ] Go";
  const done = text
    .replace("[ ] Book", "[x] Book")
    .replace("Tent,[ ]", "Tent,[x]")
    .replace("[ ] Go", "[x] Go");
  const { onSave, rerender } = show(text);
  expect(screen.getByText("1 of 4 done")).toBeTruthy();
  fireEvent.click(button("Check all"));
  await waitFor(() => expect(onSave).toHaveBeenLastCalledWith(done, true));
  rerender(<FormattedText text={done} onSave={onSave} />);
  fireEvent.click(button("Uncheck all"));
  await waitFor(() =>
    expect(onSave).toHaveBeenLastCalledWith(done.replaceAll("[x]", "[ ]"), false),
  );
});

it("offers no way to set all checks of a read-only text or of a single check", () => {
  const { rerender } = render(<FormattedText text={"- [ ] One\n- [ ] Two"} />);
  expect(screen.queryByRole("button", { name: "Check all" })).toBeNull();
  rerender(<FormattedText text="- [ ] One" onSave={async () => true} />);
  expect(screen.queryByRole("button", { name: "Check all" })).toBeNull();
});
