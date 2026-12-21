import type { Question } from "../types/contracts";

export const updatedWindowHours = 2;
const windowMs = updatedWindowHours * 3_600_000;

// Whole minutes keep the answer steady between the workspace's 30-second renders.
export function windowStart(now = Date.now()) {
  return Math.floor(now / 60_000) * 60_000 - windowMs;
}

export function changedRecently(changedUtc: string | null | undefined, now = Date.now()) {
  return !!changedUtc && Date.parse(changedUtc) >= windowStart(now);
}

// A question made inside the window is new, so only older ones count as recently updated.
export function questionUpdated(
  item: Pick<Question, "createdUtc" | "updatedUtc">,
  now = Date.now(),
) {
  return changedRecently(item.updatedUtc, now) && !changedRecently(item.createdUtc, now);
}
