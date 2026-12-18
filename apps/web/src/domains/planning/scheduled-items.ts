import type { Item, Schema, TaskList } from "../../shared/types/contracts";
import { createItem } from "./items";
import { isDay } from "./planning-route";

type Occurrence = Schema["GoogleTaskOccurrenceDto"];
export type ScheduledItem = Item & {
  readOnly: true;
  dueDate: string;
  webLink: string;
  occurrence: Occurrence;
};

export function isScheduledItem(item: Item): item is ScheduledItem {
  return "occurrence" in item;
}

// Both Google adapters return canonical links for recognized task URLs.
export function isTaskLink(value: string | null): value is string {
  return !!value && /^https:\/\/tasks\.google\.com\/task\/[A-Za-z0-9_-]+$/.test(value);
}

const unknownList = { id: "", title: "Google Tasks" };

export function mergeScheduledItems(
  items: Item[],
  occurrences: Occurrence[],
  today: string,
): Item[] {
  if (!occurrences.length) return items;

  // Match the scheduled date even when an earlier deadline moves the task to another group.
  const seen = new Set<string>();
  const lists = new Map<string, TaskList>();
  for (const { webLink, dueDate, listId, listName } of items) {
    if (!isTaskLink(webLink)) continue;
    if (dueDate) seen.add(dueDate + webLink);
    const list = lists.get(webLink);
    if (!list) lists.set(webLink, { id: listId, title: listName });
    else if (list.id !== listId) lists.set(webLink, unknownList);
  }

  const previews: ScheduledItem[] = [];
  for (const occurrence of occurrences) {
    const { webLink, scheduledDate, completed } = occurrence;
    if (completed || !isTaskLink(webLink) || scheduledDate < today) continue;
    const key = scheduledDate + webLink;
    if (seen.has(key) || !isDay(scheduledDate)) continue;
    seen.add(key);
    previews.push({
      ...createItem(lists.get(webLink) ?? unknownList, scheduledDate, occurrence.title),
      id: occurrence.id + "/" + scheduledDate,
      dueDate: scheduledDate,
      webLink,
      readOnly: true,
      updatedUtc: occurrence.updatedUtc,
      occurrence,
    });
  }
  return [...items, ...previews];
}
