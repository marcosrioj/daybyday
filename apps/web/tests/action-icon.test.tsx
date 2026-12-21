import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { ActionIcon } from "../src/shared/ui/action-icon";

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

function advance(ms: number) {
  act(() => vi.advanceTimersByTime(ms));
}

it("describes a keyboard action in its dialog and consumes Escape before the dialog", () => {
  const dismiss = vi.fn();
  render(
    <dialog open onKeyDown={dismiss}>
      <ActionIcon label="Delete task" tone="danger" hint="Review the task before deleting it.">
        <svg aria-hidden />
      </ActionIcon>
    </dialog>,
  );
  const button = screen.getByRole("button", { name: "Delete task" });
  expect(button.getAttribute("type")).toBe("button");
  act(() => button.focus());
  const tip = screen.getByRole("tooltip");
  expect(tip.closest("dialog")).toBe(screen.getByRole("dialog"));
  expect(button.getAttribute("aria-describedby")).toBe(tip.id);
  expect(tip.textContent).toBe("Review the task before deleting it.");
  fireEvent.keyDown(button, { key: "Escape" });
  expect(screen.queryByRole("tooltip")).toBeNull();
  expect(dismiss).not.toHaveBeenCalled();
  expect(document.activeElement).toBe(button);
  fireEvent.keyDown(button, { key: "Escape" });
  expect(dismiss).toHaveBeenCalledOnce();
});

it("keeps the tip open while the pointer moves across it", () => {
  vi.useFakeTimers();
  render(
    <ActionIcon label="Edit event">
      <svg aria-hidden />
    </ActionIcon>,
  );
  const button = screen.getByRole("button");
  fireEvent.pointerOver(button, { pointerType: "mouse" });
  advance(250);
  const tip = screen.getByRole("tooltip");
  expect(tip.textContent).toBe("Edit event");
  fireEvent.pointerOut(button, { pointerType: "mouse" });
  advance(60);
  fireEvent.pointerOver(tip, { pointerType: "mouse" });
  advance(300);
  expect(screen.getByRole("tooltip")).toBe(tip);
  fireEvent.pointerOut(tip, { pointerType: "mouse" });
  advance(300);
  expect(screen.queryByRole("tooltip")).toBeNull();
});

it("suppresses a touch hold, allows the next tap once and cancels on scrolling", () => {
  vi.useFakeTimers();
  const run = vi.fn();
  render(
    <ActionIcon label="Complete task" onClick={run}>
      <svg aria-hidden />
    </ActionIcon>,
  );
  const button = screen.getByRole("button");
  fireEvent.pointerDown(button, { pointerType: "touch" });
  advance(550);
  fireEvent.pointerUp(button, { pointerType: "touch" });
  expect(fireEvent.click(button)).toBe(false);
  expect(run).not.toHaveBeenCalled();
  expect(screen.getByRole("tooltip").textContent).toBe("Complete task");
  fireEvent.pointerDown(button, { pointerType: "touch" });
  advance(100);
  fireEvent.pointerUp(button, { pointerType: "touch" });
  fireEvent.click(button);
  expect(run).toHaveBeenCalledOnce();
  fireEvent.pointerDown(button, { pointerType: "touch" });
  fireEvent.pointerCancel(button, { pointerType: "touch" });
  advance(550);
  expect(screen.queryByRole("tooltip")).toBeNull();
});

it("keeps link semantics but never follows a held link", () => {
  vi.useFakeTimers();
  render(
    <ActionIcon label="View details" page="calendar" path={["task", "view", "work", "A:B"]}>
      <svg aria-hidden />
    </ActionIcon>,
  );
  const link = screen.getByRole("link", { name: "View details" });
  expect(link.getAttribute("href")).toBe("#/calendar/task/view/work/A%3AB");
  const original = location.hash;
  fireEvent.pointerDown(link, { pointerType: "touch" });
  advance(550);
  fireEvent.pointerUp(link, { pointerType: "touch" });
  fireEvent.click(link);
  expect(location.hash).toBe(original);
  fireEvent.pointerDown(document.body, { pointerType: "touch" });
  expect(screen.queryByRole("tooltip")).toBeNull();
});

it("shows only one action tip when the pointer and keyboard are on different actions", () => {
  vi.useFakeTimers();
  render(
    <>
      <ActionIcon label="View details" page="calendar" path={["task", "view", "work", "one"]}>
        <svg aria-hidden />
      </ActionIcon>
      <ActionIcon label="Defer one day">
        <svg aria-hidden />
      </ActionIcon>
    </>,
  );
  const link = screen.getByRole("link");
  act(() => link.focus());
  expect(screen.getByRole("tooltip").textContent).toBe("View details");
  fireEvent.pointerOver(screen.getByRole("button"), { pointerType: "mouse" });
  advance(250);
  expect(screen.getByRole("tooltip").textContent).toBe("Defer one day");
  expect(document.activeElement).toBe(link);
});
