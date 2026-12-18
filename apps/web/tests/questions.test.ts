import { describe, expect, it } from "vitest";
import { parseTags, pendingTags, questionSearch, tagName } from "../src/domains/questions/filters";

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

describe("tag completion", () => {
  it("replaces only the last name in a pasted list", () => {
    const { prefix, term } = pendingTags("  Café, Planning, #WOr");
    expect(tagName(term)).toEqual("wor");
    expect(parseTags(["planning"], prefix + "work")).toEqual({
      tags: ["planning", "café", "work"],
    });
    expect(tagName(" #Cafe\u0301 ")).toBe("café");
  });

  it("keeps the words before a tag and supports multi-word names", () => {
    expect(questionSearch("Morning calls #Focus time")).toEqual({
      prefix: "Morning calls",
      term: "Focus time",
    });
    expect(questionSearch("#")).toEqual({ prefix: "", term: "" });
    expect(questionSearch("C#")).toBeUndefined();
  });
});
