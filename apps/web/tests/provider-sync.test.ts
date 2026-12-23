import { describe, expect, it } from "vitest";
import { describeVersion } from "../src/domains/settings/provider-sync";

describe("describeVersion", () => {
  it("reads a task from either side through the same rows", () => {
    expect(
      describeVersion({
        title: "Report",
        description: "Notes",
        dueDate: "2026-12-22",
        completed: true,
      }),
    ).toEqual([
      ["Title", "Report"],
      ["Notes", "Notes"],
      ["When", "2026-12-22"],
      ["Done", "Yes"],
    ]);
  });

  it("tells a subtask from the same task on its own", () => {
    const task = { title: "Book the flight", completed: false };
    expect(describeVersion({ ...task, parentId: "t1" })).toEqual([
      ["Title", "Book the flight"],
      ["Done", "No"],
      ["Subtask", "Yes"],
    ]);
    expect(describeVersion({ ...task, parentId: null })).toEqual([
      ["Title", "Book the flight"],
      ["Done", "No"],
    ]);
  });

  it("reads a provider event by its summary and start", () => {
    expect(
      describeVersion({
        summary: "Dentist",
        start: { dateTime: "2026-12-22T15:00:00Z" },
        location: "Clinic",
      }),
    ).toEqual([
      ["Title", "Dentist"],
      ["Location", "Clinic"],
      ["When", "2026-12-22T15:00:00Z"],
    ]);
  });

  it("shows nothing for a version that is missing or empty", () => {
    expect(describeVersion(null)).toEqual([]);
    expect(describeVersion("text")).toEqual([]);
    expect(describeVersion({ title: "", description: "" })).toEqual([]);
  });

  it("shows what a task list conflict holds on each side", () => {
    expect(describeVersion({ title: "Errands", deleted: true })).toEqual([
      ["Title", "Errands"],
      ["Deleted here", "Yes"],
    ]);
    expect(describeVersion({ title: "Errands", tasks: 2 })).toEqual([
      ["Title", "Errands"],
      ["Tasks there", "2"],
    ]);
  });
});
