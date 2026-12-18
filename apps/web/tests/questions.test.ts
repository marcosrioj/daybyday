import { describe, expect, it } from "vitest";
import { parseTags } from "../src/domains/questions/filters";

describe("question tags", () => {
  it("normalizes accents and case while preserving the first occurrence", () => {
    expect(parseTags(["work"], "WORK, Cafe\u0301, Café, Focus time, Q1.2, follow_up, ,")).toEqual({
      tags: ["work", "café", "focus time", "q1.2", "follow_up"],
    });
  });
  it("validates the whole batch before adding any tag", () => {
    const tags = Array.from({ length: 11 }, (_, index) => "meeting-" + index);
    expect(parseTags(tags, "office, online").error).toBeDefined();
    expect(parseTags(tags, "weekday, <invalid>").error).toBeDefined();
    expect(parseTags(tags, "q".repeat(49)).error).toBeDefined();
    expect(parseTags(tags, "q".repeat(48)).tags).toHaveLength(12);
    expect(tags).toHaveLength(11);
  });
});
