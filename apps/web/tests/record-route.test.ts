import { describe, expect, it } from "vitest";
import {
  activityRecord,
  recordDestination,
  recordRoute,
  targetOf,
} from "../src/domains/planning/record-route";
import { parseRoute, routeHash } from "../src/shared/lib/route";

describe("planning detail navigation", () => {
  const task = { kind: "task", listId: "demo=1", id: "row:x" } as const;
  const event = { kind: "event", id: "studio_20261217T190000Z" } as const;
  it.each([
    ["#/today", task],
    ["#/calendar/tasks/overdue", task],
    ["#/calendar/day/2026-12-17", task],
    ["#/calendar/week/2026-12-17/series/studio", event],
    ["#/activity/view/00000000-0000-4000-8000-000000000001", task],
  ] as const)("keeps the exact source of %s through detail and comparison links", (hash, item) => {
    const { page, path } = parseRoute(hash);
    const destination = recordDestination(page, path, item);
    const parsed = parseRoute(routeHash(destination.page, [...destination.path, "view", "log-id"]));
    expect(recordRoute(parsed.page, parsed.path)).toEqual({
      ref: item,
      target: targetOf(item),
      root: destination.path,
      base: path,
      tail: ["view", "log-id"],
    });
  });

  it("keeps list aliases separate and skips ambiguous or malformed targets", () => {
    expect(activityRecord({ action: "task_create", target: "list=@default task=test" })).toEqual({
      kind: "task",
      listId: "@default",
      id: "test",
    });
    for (const target of [
      "list=demo",
      "list= task=x",
      "list=demo task=x other=1",
      "list=demo task=mcp/record",
      "primary event=other",
    ]) {
      expect(activityRecord({ action: "task_update", target })).toBeUndefined();
    }
    expect(recordRoute("calendar", ["view", "../settings"])).toBeUndefined();
    expect(recordRoute("calendar", ["task", "view", "list", "a b"])).toBeUndefined();
    expect(recordRoute("calendar", ["task", "edit", "demo", "title"])).toBeUndefined();
    expect(recordRoute("questions", ["view", "id"])).toBeUndefined();
  });
});
