import { it, expect } from "vitest";
import { parseRoute } from "../src/shared/lib/route";
import { actionDate, createItem } from "../src/domains/planning/items";
import { eventsOnDay, newEvent } from "../src/domains/planning/calendar";
import {
  conflictingIds,
  daysLate,
  taskPeriods,
  upcomingEvents,
  weekStart,
} from "../src/domains/planning/outlook";
import {
  calendarBase,
  calendarSection,
  isDay,
  planningRoute,
} from "../src/domains/planning/planning-route";

const today = "2026-12-17";

it("treats deadlines as independent dates without counting a task twice", () => {
  const draft = createItem({ id: "one", title: "Home" }, "2026-12-20");
  const urgent = { ...draft, deadline: "2026-12-16" };
  const current = { ...draft, dueDate: null, deadline: today };
  const periods = taskPeriods([draft, urgent, current, { ...draft, dueDate: null }], today);
  expect(actionDate(urgent)).toBe(urgent.deadline);
  expect(Object.fromEntries(periods.map(({ key, items }) => [key, items.length]))).toEqual({
    any: 4,
    overdue: 1,
    new: 0,
    today: 1,
    next: 1,
    future: 1,
    undated: 1,
    deadline: 2,
  });
});

it("includes future tasks beyond a week without projecting completed occurrences", () => {
  const list = { id: "one", title: "Home" };
  const tomorrow = createItem(list, "2026-12-18", "Return books");
  const nextWeek = createItem(list, "2026-12-24", "Collect supplies");
  const later = createItem(list, "2027-02-08", "Renew membership");
  const deadlineOnly = { ...createItem(list, null), deadline: "2027-01-18" };
  const tasks = [
    tomorrow,
    nextWeek,
    later,
    deadlineOnly,
    { ...later, deadline: today },
    { ...later, dueDate: "2026-12-08", completed: true },
    createItem(list, null),
  ];
  const periods = taskPeriods(tasks, today);
  expect(periods.find((p) => p.key === "next")?.items).toEqual([tomorrow, nextWeek]);
  expect(periods.find((p) => p.key === "future")?.items).toEqual([
    tomorrow,
    nextWeek,
    later,
    deadlineOnly,
  ]);
});

it("excludes free and touching events from conflicts, even with overlapping time zones", () => {
  const base = newEvent(today);
  const timed = (id: string, start: string, end: string) => ({
    ...base,
    id,
    startUtc: today + "T" + start,
    endUtc: today + "T" + end,
  });
  const events = [
    timed("inside", "18:00Z", "18:15Z"),
    timed("touching", "19:00Z", "19:15Z"),
    timed("long", "09:00-08:00", "11:00-08:00"),
    timed("last", "18:45Z", "19:00Z"),
    { ...timed("free", "18:00Z", "20:00Z"), transparency: "transparent" },
  ];
  expect(conflictingIds(events)).toEqual(new Set(["long", "inside", "last"]));
  const end = Date.parse(today + "T19:00Z");
  expect(
    upcomingEvents([...events, base, newEvent("2026-12-16")], today, end).map((event) => event.id),
  ).toEqual(["touching", "free", base.id]);
});

it("keeps completed all-day and timed events on their day but out of Upcoming", () => {
  const completed = { ...newEvent(today), completed: true };
  const timed = {
    ...completed,
    id: "meeting",
    startUtc: today + "T17:00:00Z",
    endUtc: today + "T18:00:00Z",
    dueDate: null,
    endDate: null,
  };
  const events = [completed, timed];
  expect(eventsOnDay(events, today, "America/Vancouver")).toEqual(events);
  expect(upcomingEvents(events, today, Date.parse(today + "T16:00:00Z"))).toEqual([]);
});

it("decodes each opaque route segment once and safely handles invalid dates or escapes", () => {
  const { page, path } = parseRoute(
    "#/calendar/tasks/next/task/edit/group%2Fid/item%252Fid/delete",
  );
  expect(planningRoute(page, path)).toMatchObject({
    base: ["tasks", "next"],
    editor: { kind: "task", action: "edit", group: "group/id", id: "item%2Fid" },
  });
  for (const invalid of ["#/not-a-page", "#/tasks/edit/%80", "#/calendar/%00", "#/inbox"]) {
    expect(parseRoute(invalid)).toEqual({ page: "today", path: [] });
  }
  expect(isDay("2026-02-29")).toBe(false);
  expect(isDay("2028-02-29")).toBe(true);
});

it("lists recently created tasks under New without hiding them from their dates", () => {
  const list = { id: "one", title: "Home" };
  const created = { ...createItem(list, "2026-12-19", "Water the plants"), id: "a" };
  const undated = { ...createItem(list, null, "Book a dentist"), id: "b" };
  const older = { ...createItem(list, "2026-12-19", "Renew a pass"), id: "c" };
  const periods = taskPeriods([created, undated, older], today, new Set(["one:a", "one:b"]));
  expect(periods.find((p) => p.key === "new")?.items).toEqual([created, undated]);
  expect(periods.find((p) => p.key === "next")?.items).toEqual([created, older]);
  expect(periods.find((p) => p.key === "undated")?.items).toEqual([undated]);
  expect(taskPeriods([created], today).find((p) => p.key === "new")?.items).toEqual([]);
});

it("starts each week on Monday and counts the days an open task is late", () => {
  expect(weekStart("2026-12-20")).toBe("2026-12-14");
  expect(weekStart("2026-12-14")).toBe("2026-12-14");
  expect(weekStart("2026-12-21")).toBe("2026-12-21");
  expect(daysLate("2026-12-16", today)).toBe(1);
  expect(daysLate("2026-12-10", today)).toBe(7);
});

it("keeps a chosen day in its week and ignores the retired views", () => {
  expect(calendarBase(["day", "2026-12-23", "task", "view", "one", "a"])).toEqual([
    "day",
    "2026-12-23",
  ]);
  expect(calendarBase(["tasks", "new"])).toEqual(["tasks", "new"]);
  expect(calendarBase(["upcoming", "2026-12-17"])).toEqual([]);
  // Choosing another day of the same week keeps the scroll position and focus.
  const week = calendarSection(["week", "2026-12-21"], today);
  expect(calendarSection(["day", "2026-12-23"], today)).toEqual(week);
  expect(calendarSection(["day", "2026-12-28"], today)).not.toEqual(week);
  // The default address is the current week.
  expect(calendarSection([], today)).toEqual(calendarSection(["day", "2026-12-14"], today));
  expect(calendarSection(["tasks", "overdue"], today)).toEqual(["tasks", "overdue"]);
});
