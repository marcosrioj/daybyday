import { describe, expect, it } from "vitest";
import {
  buildRepeat,
  describeRepeat,
  noRepeat,
  parseRepeat,
  reminderInput,
  reminderInstant,
  reminderInstants,
  repeatProblem,
  sameRepeat,
} from "../src/domains/planning/task-repeat";

describe("task repeat rules", () => {
  it("round-trips the schedules the form can write", () => {
    for (const rule of [
      "RRULE:FREQ=DAILY",
      "RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;COUNT=6",
      "RRULE:FREQ=MONTHLY;UNTIL=20271231",
      "RRULE:FREQ=YEARLY;INTERVAL=3",
    ]) {
      const draft = parseRepeat(rule);
      expect(draft).not.toBe("custom");
      expect(buildRepeat(draft as never)).toBe(rule);
    }
  });

  it("reads a rule without its prefix and in lower case", () => {
    expect(parseRepeat("freq=weekly;byday=fr")).toMatchObject({
      frequency: "weekly",
      days: ["FR"],
    });
  });

  it("orders weekdays and drops the interval of one", () => {
    expect(buildRepeat({ ...noRepeat, frequency: "weekly", interval: 1, days: ["WE", "MO"] })).toBe(
      "RRULE:FREQ=WEEKLY;BYDAY=MO,WE",
    );
  });

  it("keeps a rule the form cannot show as custom", () => {
    for (const rule of [
      "RRULE:FREQ=MONTHLY;BYDAY=2TU",
      "RRULE:FREQ=MONTHLY;BYMONTHDAY=15",
      "RRULE:FREQ=YEARLY;BYMONTH=3",
      "RRULE:FREQ=DAILY;UNTIL=20271231T000000Z",
      "RRULE:FREQ=DAILY;COUNT=2;UNTIL=20271231",
      "RRULE:FREQ=HOURLY",
      "RRULE:FREQ=DAILY;FREQ=WEEKLY",
      "RRULE:FREQ=DAILY;BYDAY=MO",
      "RRULE:INTERVAL=2",
    ]) {
      expect(parseRepeat(rule), rule).toBe("custom");
    }
  });

  it("treats no rule as no repeat", () => {
    expect(parseRepeat(null)).toEqual(noRepeat);
    expect(buildRepeat(noRepeat)).toBeNull();
    expect(sameRepeat(parseRepeat(""), noRepeat)).toBe(true);
    expect(sameRepeat("custom", "custom")).toBe(true);
    expect(sameRepeat("custom", noRepeat)).toBe(false);
  });

  it("describes a rule in plain words", () => {
    expect(describeRepeat("RRULE:FREQ=DAILY")).toBe("Repeats every day");
    expect(describeRepeat("RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;COUNT=1")).toBe(
      "Repeats every 2 weeks on Mon, Wed, 1 time in all",
    );
    expect(describeRepeat("RRULE:FREQ=MONTHLY;UNTIL=20271231")).toBe(
      "Repeats every month until 2027-12-31",
    );
    expect(describeRepeat("RRULE:FREQ=MONTHLY;BYMONTHDAY=15")).toBe("Repeats on a custom schedule");
    expect(describeRepeat(null)).toBe("Does not repeat");
  });

  it("names what stops a repeating task from saving", () => {
    const daily = { ...noRepeat, frequency: "daily" as const };
    const base = { date: "2026-12-21", deadline: "", subtask: false };
    expect(repeatProblem(daily, base)).toBe("");
    expect(repeatProblem(noRepeat, { ...base, date: "", deadline: "2026-12-30" })).toBe("");
    expect(repeatProblem("custom", { ...base, date: "" })).toBe("");
    expect(repeatProblem(daily, { ...base, date: "" })).toMatch(/scheduled date/);
    expect(repeatProblem(daily, { ...base, deadline: "2026-12-30" })).toMatch(/deadline/);
    expect(repeatProblem(daily, { ...base, subtask: true })).toMatch(/subtask/);
    expect(repeatProblem({ ...daily, ends: "until", until: "2026-12-01" }, base)).toMatch(
      /comes before/,
    );
    expect(repeatProblem({ ...daily, ends: "until", until: "" }, base)).toMatch(/last date/);
  });
});

describe("task reminders", () => {
  it("converts between a local time and an instant in the chosen zone", () => {
    expect(reminderInstant("2026-12-21T09:30", "America/Toronto")).toBe("2026-12-21T14:30:00Z");
    expect(reminderInstant("2026-07-21T09:30", "America/Toronto")).toBe("2026-07-21T13:30:00Z");
    expect(reminderInput("2026-12-21T14:30:00Z", "America/Toronto")).toBe("2026-12-21T09:30");
    expect(reminderInput("2026-12-21T14:30:00Z", "UTC")).toBe("2026-12-21T14:30");
  });

  it("refuses text that is not a local time", () => {
    expect(reminderInstant("", "UTC")).toBeNull();
    expect(reminderInstant("2026-12-21", "UTC")).toBeNull();
    expect(reminderInstant("2026-13-40T99:00", "UTC")).toBeNull();
  });

  it("sends valid, distinct reminders in order", () => {
    expect(
      reminderInstants(["2026-12-22T10:00", "", "2026-12-21T10:00", "2026-12-22T10:00"], "UTC"),
    ).toEqual(["2026-12-21T10:00:00Z", "2026-12-22T10:00:00Z"]);
  });
});
