import type { Item } from "../../shared/types/contracts";

// A reminder is announced by an open tab. One that fell due while no tab was open is still announced when the
// app opens, as long as it is no older than this.
export const reminderWindowMs = 12 * 60 * 60 * 1000;
const keepSeenMs = 48 * 60 * 60 * 1000;
const storageKey = "dbd.reminders.seen";

export type DueReminder = { key: string; item: Item; atUtc: string };

export function reminderKey(id: string, atUtc: string) {
  return id + "|" + atUtc;
}

// The reminders of open tasks that are due now and not announced yet, earliest first.
export function dueReminders(
  items: readonly Item[],
  now: number,
  seen: ReadonlySet<string>,
): DueReminder[] {
  const due: DueReminder[] = [];
  for (const item of items) {
    if (item.completed || !item.reminders?.length) continue;
    for (const { atUtc } of item.reminders) {
      const at = Date.parse(atUtc);
      if (Number.isNaN(at) || at > now || at < now - reminderWindowMs) continue;
      const key = reminderKey(item.id, atUtc);
      if (!seen.has(key)) due.push({ key, item, atUtc });
    }
  }
  return due.sort(
    (a, b) => Date.parse(a.atUtc) - Date.parse(b.atUtc) || a.key.localeCompare(b.key),
  );
}

export function readSeen(): Set<string> {
  try {
    const parsed: unknown = JSON.parse(localStorage.getItem(storageKey) ?? "[]");
    return new Set(Array.isArray(parsed) ? parsed.filter((key) => typeof key === "string") : []);
  } catch {
    return new Set();
  }
}

// Remembers the announced reminders and forgets the ones too old to be announced again.
export function writeSeen(seen: ReadonlySet<string>, now: number) {
  const kept = [...seen].filter((key) => {
    const at = Date.parse(key.slice(key.indexOf("|") + 1));
    return !Number.isNaN(at) && at > now - keepSeenMs;
  });
  try {
    localStorage.setItem(storageKey, JSON.stringify(kept.slice(-500)));
  } catch {
    // Without storage a reminder can repeat after a reload. Keep the choice for this tab.
  }
}
