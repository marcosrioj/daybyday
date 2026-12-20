import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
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
  fireEvent.doubleClick(screen.getByText("Paper"));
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
