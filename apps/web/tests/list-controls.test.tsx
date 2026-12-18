import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, renderHook, act } from "@testing-library/react";
import {
  ChildListPagination,
  ListFilters,
  ListPagination,
  useListPage,
} from "../src/shared/ui/list-controls";

afterEach(cleanup);

it("keeps search and clearing available with filters collapsed and during refresh", () => {
  const clear = vi.fn();
  const view = (count: number, fetching: boolean) => (
    <ListFilters
      search={<input aria-label="Search" />}
      query="workshop"
      count={count}
      fetching={fetching}
      clear={clear}
    >
      <select aria-label="Status" />
    </ListFilters>
  );
  const { rerender } = render(view(1, false));
  const filters = screen.getByRole("button", { name: "Filters" });
  expect(filters.getAttribute("aria-expanded")).toBe("false");
  expect(filters.textContent).toContain("1");
  expect(screen.queryByRole("combobox")).toBeNull();
  fireEvent.click(screen.getByRole("button", { name: "Clear (2)" }));
  expect(clear).toHaveBeenCalledOnce();
  const search = screen.getByRole("textbox");
  fireEvent.click(filters);
  rerender(view(0, true));
  expect(screen.getByRole("status", { name: "Refreshing results" })).toBeTruthy();
  expect(screen.getByRole("textbox")).toBe(search);
  expect(screen.getByRole("combobox")).toBeTruthy();
  expect(filters.getAttribute("aria-expanded")).toBe("true");
});

it("clamps a shrinking local list and resets after filters change", () => {
  const rows = Array.from({ length: 51 }, (_, i) => i);
  const { result, rerender } = renderHook(
    ({ size, scope }) => useListPage(rows.slice(0, size), scope),
    {
      initialProps: { size: 51, scope: "first" },
    },
  );
  act(() => result.current.change(3));
  expect(result.current.rows).toEqual([50]);
  rerender({ size: 50, scope: "first" });
  expect(result.current.page).toBe(2);
  rerender({ size: 50, scope: "second" });
  expect(result.current.page).toBe(1);
  expect(result.current.rows).toHaveLength(25);
});

it("offers only known navigation on server pages without a total", () => {
  const change = vi.fn();
  render(<ListPagination page={3} more={false} change={change} />);
  expect(screen.getByRole("status").textContent).toBe("Page 3");
  expect(screen.getByRole("button", { name: "Next" }).hasAttribute("disabled")).toBe(true);
  fireEvent.click(screen.getByRole("button", { name: "Previous" }));
  expect(change).toHaveBeenCalledWith(2);
});

it("offers 5, 10 and 20 rows for longer child lists even when all results fit", () => {
  const change = vi.fn();
  const resize = vi.fn();
  const view = (total: number, size: number) => (
    <ChildListPagination total={total} page={1} size={size} change={change} resize={resize} />
  );
  const { rerender } = render(view(5, 5));
  expect(screen.queryByRole("navigation")).toBeNull();
  rerender(view(11, 5));
  expect(screen.getAllByRole("option").map((option) => option.textContent)).toEqual([
    "5",
    "10",
    "20",
  ]);
  fireEvent.click(screen.getByRole("button", { name: "Next" }));
  expect(change).toHaveBeenCalledWith(2);
  fireEvent.change(screen.getByRole("combobox", { name: "Rows per page" }), {
    target: { value: "20" },
  });
  expect(resize).toHaveBeenCalledWith(20);
  rerender(view(11, 20));
  expect(screen.getByRole("status").textContent).toBe("Page 1 of 1");
  expect(screen.getByRole("combobox")).toBeTruthy();
});
