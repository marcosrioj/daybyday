import { useEffect, useEffectEvent } from "react";
import { visit } from "../../shared/lib/route";
import type { Item } from "../../shared/types/contracts";
import { recordDestination } from "./record-route";
import { dueReminders, readSeen, writeSeen } from "./task-reminders";

// Announces the reminders of open tasks when they fall due. It runs while a tab is open and checks again on each
// tick of the workspace clock and whenever the tasks change.
export function useTaskReminders(
  items: readonly Item[],
  clock: number,
  remind: (titles: string[], open: () => void) => void,
) {
  const announce = useEffectEvent(remind);
  useEffect(() => {
    const now = Date.now();
    const seen = readSeen();
    const due = dueReminders(items, now, seen);
    if (!due.length) return;
    for (const { key } of due) seen.add(key);
    writeSeen(seen, now);
    const first = due[0].item;
    announce(
      due.map(({ item }) => item.title),
      () => {
        const destination =
          due.length === 1
            ? recordDestination("calendar", [], {
                kind: "task",
                id: first.id,
                listId: first.listId,
              })
            : { page: "calendar" as const, path: ["tasks"] };
        visit(destination.page, destination.path);
      },
    );
  }, [items, clock]);
}
