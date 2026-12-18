import { useState } from "react";
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { Field, SetupProgress } from "../src/shared/ui/form-fields";
import { SearchSelect, TimeZoneField } from "../src/shared/ui/search-select";

afterEach(cleanup);

const options = [
  { label: "Workshop", value: "work" },
  { label: "Résumé", value: "cv" },
];

function Picker({ select }: { select: (value: string) => void }) {
  const [value, setValue] = useState("work");
  return (
    <SearchSelect
      label="Parent task"
      description="Choose an open task."
      options={options}
      placeholder="Find a task"
      clearLabel="No parent"
      value={value}
      onChange={(next) => {
        select(next);
        setValue(next);
      }}
    />
  );
}

it("searches locally without accents and commits only an option ID", () => {
  const select = vi.fn();
  render(<Picker select={select} />);
  const field = screen.getByRole("combobox", { name: "Parent task" });
  fireEvent.focus(field);
  fireEvent.change(field, { target: { value: "resume" } });
  const option = screen.getByRole("option", { name: "Résumé" });
  fireEvent.keyDown(field, { key: "ArrowDown" });
  expect(field.getAttribute("aria-activedescendant")).toBe(option.id);
  expect(select).not.toHaveBeenCalled();
  expect(fireEvent.keyDown(field, { key: "Enter" })).toBe(false);
  expect(select).toHaveBeenCalledWith("cv");
  expect(screen.queryByRole("listbox")).toBeNull();
  expect(screen.getByDisplayValue("Résumé")).toBe(field);
});

it("discards a search on Escape or blur, and clears only by explicit selection", () => {
  const select = vi.fn();
  render(<Picker select={select} />);
  const field = screen.getByRole("combobox");
  fireEvent.click(field);
  fireEvent.change(field, { target: { value: "missing" } });
  expect(screen.getByRole("status").textContent).toBe("No matches found.");
  expect(fireEvent.keyDown(field, { key: "Enter" })).toBe(false);
  expect(fireEvent.keyDown(field, { key: "Escape" })).toBe(false);
  expect(fireEvent.keyDown(field, { key: "Escape" })).toBe(true);
  expect(screen.getByDisplayValue("Workshop")).toBe(field);
  fireEvent.focus(field);
  fireEvent.change(field, { target: { value: "rés" } });
  fireEvent.blur(field);
  expect(select).not.toHaveBeenCalled();
  fireEvent.click(field);
  fireEvent.click(screen.getByRole("option", { name: "No parent" }));
  expect(select).toHaveBeenCalledWith("");
  expect(screen.getByDisplayValue("")).toBe(field);
});

it("connects descriptions to fields and removes progress when required fields are present", () => {
  const { rerender } = render(
    <>
      <Field label="Title" description="Choose a short name.">
        <input aria-describedby="validation" />
      </Field>
      <span id="validation">Enter a title.</span>
      <SetupProgress steps={{ Title: false, Date: true }} />
    </>,
  );
  const input = screen.getByRole("textbox", {
    name: "Title",
    description: "Choose a short name. Enter a title.",
  });
  expect(screen.getByLabelText("Title")).toBe(input);
  expect(screen.getByRole("status").textContent).toContain("1 of 2");
  rerender(<SetupProgress steps={{ Title: true, Date: true }} />);
  expect(screen.queryByRole("progressbar")).toBeNull();
});

it("keeps an existing zone and searches multi-word city names using spaces", () => {
  const select = vi.fn();
  render(
    <TimeZoneField description="Choose a local time zone." value="US/Pacific" onChange={select} />,
  );
  const field = screen.getByRole("combobox", { name: "Time zone" });
  expect(screen.getByDisplayValue("US/Pacific")).toBe(field);
  fireEvent.change(field, { target: { value: "new york" } });
  fireEvent.click(screen.getByRole("option", { name: "America/New_York" }));
  expect(select).toHaveBeenCalledWith("America/New_York");
});
