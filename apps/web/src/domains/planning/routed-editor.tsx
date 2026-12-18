import { useState } from "react";
import { Dialog } from "../../shared/ui/controls";
import type { Entry } from "../../shared/types/contracts";
import { Editor } from "./editor";
import { newEvent } from "./calendar";
import { createItem } from "./items";
import { type planningRoute, isDay } from "./planning-route";
import { useCalendar } from "./google-calendar";
import { useTasks } from "./google-tasks";
import type { PlanningProps } from "./rows";

type Props = Omit<PlanningProps, "open"> & {
  route: NonNullable<ReturnType<typeof planningRoute>["editor"]>;
  open: (item: Entry | null) => void;
  snapshot?: Entry;
};

// Pin the first available version, even on a direct link. A background
// refresh can remove the task without discarding an open draft or write result.
function Snapshot({ entry, ...props }: Props & { entry?: Entry }) {
  const [original, setOriginal] = useState(entry);
  if (!original && entry) setOriginal(entry);
  if (!original) return <Missing {...props} />;
  return <Editor item={original} {...props} />;
}

function Missing({ open, connect }: Props) {
  return (
    <Dialog title="Item unavailable" close={() => open(null)}>
      <p>Check your Google connection or find the latest item in the workspace.</p>
      <button className="inline-link" onClick={connect}>
        Google settings
      </button>
    </Dialog>
  );
}

function ExistingEvent(props: Props) {
  const calendar = useCalendar(props.route.group, 1);
  const event = calendar.data?.events.find((item) => item.id === props.route.id);
  if (calendar.isPending) return <p role="status">Loading event…</p>;
  if (!calendar.isSuccess || !calendar.data.connected || !event) return <Missing {...props} />;
  return <Snapshot entry={{ ...event, kind: "event" }} {...props} />;
}

export function RoutedEditor(props: Props) {
  const { route, snapshot, today, lists, items } = props;
  const tasks = useTasks();
  if (snapshot) return <Snapshot entry={snapshot} {...props} />;
  const { group, id, kind, action } = route;
  if (kind === "event") {
    if (group && !isDay(group)) return <Missing {...props} />;
    if (action === "new") return <Snapshot entry={newEvent(group || today)} {...props} />;
    if (!group || !id) return <Missing {...props} />;
    return <ExistingEvent {...props} />;
  }
  if (tasks.isPending) return <p role="status">Loading task…</p>;
  const list = group ? lists.find((list) => list.id === group) : lists[0];
  const entry =
    action === "new" && list
      ? createItem(list, isDay(id) ? id : null)
      : items.find((task) => task.listId === group && task.id === id);
  return <Snapshot entry={entry} {...props} />;
}
