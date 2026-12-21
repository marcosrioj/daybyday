import { beforeEach, describe, expect, it } from "vitest";
import {
  dueReminders,
  readSeen,
  reminderKey,
  reminderWindowMs,
  writeSeen,
} from "../src/domains/planning/task-reminders";
import type { Item } from "../src/shared/types/contracts";

const now = Date.parse("2026-12-21T15:00:00Z");
const task = (id: string, reminders: string[], completed = false) =>
  ({
    id,
    kind: "task",
    title: "Task " + id,
    completed,
    reminders: reminders.map((atUtc) => ({ atUtc })),
  }) as unknown as Item;

describe("due task reminders", () => {
  it("lists reminders that are due and not announced, earliest first", () => {
    const items = [
      task("b", ["2026-12-21T14:00:00Z"]),
      task("a", ["2026-12-21T09:00:00Z", "2026-12-21T16:00:00Z"]),
    ];
    expect(dueReminders(items, now, new Set()).map((due) => due.key)).toEqual([
      reminderKey("a", "2026-12-21T09:00:00Z"),
      reminderKey("b", "2026-12-21T14:00:00Z"),
    ]);
  });

  it("skips a completed task, a future time, a stale time and one already seen", () => {
    const stale = new Date(now - reminderWindowMs - 60_000).toISOString();
    const items = [
      task("done", ["2026-12-21T14:00:00Z"], true),
      task("future", ["2026-12-21T15:00:01Z"]),
      task("stale", [stale.replace(".000Z", "Z")]),
      task("seen", ["2026-12-21T13:00:00Z"]),
      task("none", []),
      { ...task("bad", ["not a time"]) },
    ];
    const seen = new Set([reminderKey("seen", "2026-12-21T13:00:00Z")]);
    expect(dueReminders(items, now, seen)).toEqual([]);
  });

  it("includes a reminder due this very moment", () => {
    expect(dueReminders([task("a", ["2026-12-21T15:00:00Z"])], now, new Set())).toHaveLength(1);
  });
});

describe("announced reminders", () => {
  beforeEach(() => localStorage.clear());

  it("are remembered between reads and old ones are forgotten", () => {
    const fresh = reminderKey("a", "2026-12-21T14:00:00Z");
    const old = reminderKey("b", "2026-12-10T14:00:00Z");
    writeSeen(new Set([fresh, old, "broken"]), now);
    expect([...readSeen()]).toEqual([fresh]);
  });

  it("read as empty when the stored value is damaged", () => {
    localStorage.setItem("dbd.reminders.seen", "{not json");
    expect(readSeen().size).toBe(0);
    localStorage.setItem("dbd.reminders.seen", JSON.stringify([1, "a|2026-12-21T14:00:00Z"]));
    expect([...readSeen()]).toEqual(["a|2026-12-21T14:00:00Z"]);
  });
});
