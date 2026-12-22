import type { Item, Schema } from "../../shared/types/contracts";
import { createItem } from "./items";
import { isDay } from "./planning-route";

type Occurrence = Schema["TaskOccurrenceDto"];
export type ScheduledItem = Item & {
  readOnly: true;
  dueDate: string;
  occurrence: Occurrence;
};

export function isScheduledItem(item: Item): item is ScheduledItem {
  return "occurrence" in item;
}

// A repeating task is one record on its next open date. The later dates its rule gives appear as previews that lead back
// to that task. Completing the task opens it on the next date.
export function mergeScheduledItems(
  items: Item[],
  occurrences: Occurrence[],
  today: string,
): Item[] {
  if (!occurrences.length) return items;
  const tasks = new Map(items.map((item) => [item.id, item]));
  const seen = new Set<string>();
  const previews: ScheduledItem[] = [];
  for (const occurrence of occurrences) {
    const { id, scheduledDate, title } = occurrence;
    const task = tasks.get(id);
    const key = id + "/" + scheduledDate;
    if (
      !task ||
      seen.has(key) ||
      !isDay(scheduledDate) ||
      scheduledDate < today ||
      scheduledDate === task.dueDate
    )
      continue;
    seen.add(key);
    previews.push({
      ...createItem({ id: task.listId, title: task.listName }, scheduledDate, title),
      id: key,
      dueDate: scheduledDate,
      readOnly: true,
      priority: task.priority,
      updatedUtc: task.updatedUtc,
      occurrence,
    });
  }
  return [...items, ...previews];
}
