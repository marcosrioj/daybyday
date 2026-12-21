import { expect, it } from "vitest";
import { changedRecently, questionUpdated } from "../src/shared/lib/recent";

const now = Date.parse("2026-12-17T19:00:30Z");

it("counts a change inside the 2-hour window and nothing older", () => {
  expect(changedRecently("2026-12-17T18:59:00Z", now)).toBe(true);
  expect(changedRecently("2026-12-17T17:00:00Z", now)).toBe(true);
  expect(changedRecently("2026-12-17T16:59:59Z", now)).toBe(false);
  expect(changedRecently(null, now)).toBe(false);
  expect(changedRecently(undefined, now)).toBe(false);
});

it("marks only questions that were created before the window", () => {
  const edited = { createdUtc: "2026-12-15T10:00:00Z", updatedUtc: "2026-12-17T18:30:00Z" };
  const fresh = { createdUtc: "2026-12-17T18:00:00Z", updatedUtc: "2026-12-17T18:30:00Z" };
  const stale = { createdUtc: "2026-12-15T10:00:00Z", updatedUtc: "2026-12-16T10:00:00Z" };
  expect(questionUpdated(edited, now)).toBe(true);
  expect(questionUpdated(fresh, now)).toBe(false);
  expect(questionUpdated(stale, now)).toBe(false);
});
