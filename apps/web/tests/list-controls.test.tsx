import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, renderHook, act } from "@testing-library/react";
import { ListFilters } from "../src/shared/ui/list-controls";
import { ListPagination, useListPage, usePageSize } from "../src/shared/ui/pagination";
import { useRowSelection } from "../src/shared/ui/selection";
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

it("reports a minimum page count until a server list shows its end", () => {
  const { result } = renderHook(() => usePageSize("activity"));
  const view = (more: boolean) => (
    <ListPagination page={2} count={10} preference={result.current} more={more} change={vi.fn()} />
  );
  const { rerender } = render(view(true));
  expect(screen.getByRole("status").textContent).toBe("Page 2 of 3+");
  expect(screen.getByRole("status").getAttribute("title")).toContain("At least 3 pages");
  rerender(view(false));
  expect(screen.getByRole("status").textContent).toBe("Page 2 of 2");
  expect(screen.getByRole("status").getAttribute("title")).toBeNull();
});

it("offers only confirmed destinations on server pages without a total", () => {
  const change = vi.fn();
  const { result } = renderHook(() => usePageSize("activity"));
  render(
    <ListPagination page={3} count={4} preference={result.current} more={false} change={change} />,
  );
  expect(screen.getByRole("status").textContent).toBe("Page 3 of 3");
  expect(screen.getByText("51–54")).toBeTruthy();
  expect(screen.queryByRole("button", { name: "Last page" })).toBeNull();
  expect(screen.queryByRole("button", { name: "Page 4" })).toBeNull();
  expect(screen.getByRole("button", { name: "Next" }).hasAttribute("disabled")).toBe(true);
  fireEvent.click(screen.getByRole("button", { name: "Previous" }));
  expect(change).toHaveBeenCalledWith(2);
  fireEvent.click(screen.getByRole("button", { name: "First page" }));
  expect(change).toHaveBeenCalledWith(1);
  expect(result.current.options).toEqual([5, 10, 25, 50]);
});

it("retains schedule sizes when all rows fit and resets to page one after resizing", () => {
  const change = vi.fn();
  const { result } = renderHook(() => usePageSize("schedules"));
  const view = (total: number) => (
    <ListPagination
      total={total}
      count={Math.min(total, result.current.size)}
      page={1}
      change={change}
      preference={result.current}
    />
  );
  const { rerender } = render(view(5));
  expect(screen.queryByRole("navigation")).toBeNull();
  rerender(view(11));
  expect(screen.getAllByRole("option").map((option) => option.textContent)).toEqual([
    "5",
    "10",
    "20",
    "25",
    "50",
    "100",
  ]);
  fireEvent.click(screen.getByRole("button", { name: "Next" }));
  expect(change).toHaveBeenCalledWith(2);
  fireEvent.change(screen.getByRole("combobox", { name: "Rows per page" }), {
    target: { value: "20" },
  });
  expect(change).toHaveBeenLastCalledWith(1);
  rerender(view(11));
  expect(screen.getByRole("status").textContent).toBe("Page 1 of 1");
  expect(screen.getByRole("combobox")).toBeTruthy();
  expect(renderHook(() => usePageSize("schedules")).result.current.size).toBe(20);
  expect(renderHook(() => usePageSize("calendar")).result.current.size).toBe(25);
  localStorage.removeItem("dbd.rows.schedules");
});

it("validates page jumps and displays a bounded page window", () => {
  const change = vi.fn();
  const { result } = renderHook(() => usePageSize("calendar"));
  render(
    <ListPagination
      total={2477}
      count={25}
      page={10}
      change={change}
      preference={result.current}
    />,
  );
  expect(screen.getByText("226–250 of 2477")).toBeTruthy();
  expect(screen.getAllByRole("button", { name: /^Page / })).toHaveLength(5);
  const jump = screen.getByRole("spinbutton", { name: "Go to page" });
  fireEvent.change(jump, { target: { value: "101" } });
  fireEvent.click(screen.getByRole("button", { name: "Go" }));
  expect(change).not.toHaveBeenCalled();
  fireEvent.change(jump, { target: { value: "99" } });
  fireEvent.click(screen.getByRole("button", { name: "Go" }));
  expect(change).toHaveBeenCalledWith(99);
  fireEvent.click(screen.getByRole("button", { name: "Last page" }));
  expect(change).toHaveBeenCalledWith(100);
});

it("bounds writes even when more than 25 records are visible", () => {
  const rows = Array.from({ length: 50 }, (_, i) => String(i));
  const { result } = renderHook(() => useRowSelection(rows, "tasks", (row) => row, 25));
  act(() => result.current.toggle("49"));
  act(() => result.current.selectAll());
  expect(result.current.selected).toContain("49");
  expect(result.current.full).toBe(true);
  act(() => result.current.toggle("30"));
  expect(result.current.selected).toHaveLength(25);
  expect(result.current.selected).not.toContain("30");
});
