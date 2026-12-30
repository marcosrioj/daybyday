import type { Page } from "../../shared/constants/app";
import type { Activity } from "../../shared/types/contracts";
import { planningRoute } from "./planning-route";

export type RecordRef =
  { kind: "task"; listId: string; id: string } | { kind: "event"; id: string };

export function targetOf(ref: RecordRef) {
  return ref.kind === "task" ? `list=${ref.listId} task=${ref.id}` : `primary event=${ref.id}`;
}

// A text message names its task by the ID alone, which is all that a link needs.
export const itemRef = (kind: string, id: string): RecordRef =>
  kind === "task" ? { kind, listId: "@default", id } : { kind: "event", id };

// Never infer a relationship from the title, the outcome or a date range. A text message belongs to the task or event that
// it is about.
export function activityRecord({
  action,
  target,
}: Pick<Activity, "action" | "target">): RecordRef | undefined {
  const ref = parseTarget(target);
  if (ref && (action.startsWith(ref.kind + "_") || /^(sms|mail|messages)_/.test(action)))
    return ref;
}

function parseTarget(target: string): RecordRef | undefined {
  if (!target) return;
  if (target.startsWith("list=")) {
    const match = /^list=(@default|[A-Za-z0-9_:=-]{1,512}) task=([A-Za-z0-9_:=-]{1,512})$/.exec(
      target,
    );
    if (match) return { kind: "task", listId: match[1], id: match[2] };
  } else {
    const match = /^primary event=([a-zA-Z0-9_-]{1,1200})$/.exec(target);
    if (match) return { kind: "event", id: match[1] };
  }
}

export function recordDestination(page: Page, path: string[], ref: RecordRef) {
  const fromInteraction = page === "activity" && path[0] === "view" && !!path[1];
  const source = page === "today" || fromInteraction || page === "calendar" ? page : "calendar";
  const base = fromInteraction
    ? path.slice(0, 2)
    : source === page
      ? planningRoute(page, path).base
      : [];
  const prefix = source === "today" || fromInteraction || ref.kind === "task" ? [ref.kind] : [];
  const ids = ref.kind === "task" ? [ref.listId, ref.id] : [ref.id];
  return { page: source, path: [...base, ...prefix, "view", ...ids] };
}

export function recordRoute(page: Page, path: string[]) {
  const fromInteraction = page === "activity" && path[0] === "view" && !!path[1];
  const base = fromInteraction ? path.slice(0, 2) : planningRoute(page, path).base;
  // Events keep short calendar paths. Tasks, and anything opened from Today, name their kind.
  const typed =
    page === "today" || fromInteraction || (page === "calendar" && path[base.length] === "task");
  const kind = typed ? path[base.length] : page === "calendar" ? "event" : null;
  const marker = base.length + Number(typed);
  if ((kind !== "task" && kind !== "event") || path[marker] !== "view") return;
  const end = marker + (kind === "task" ? 3 : 2);
  const id = path[end - 1];
  if (!id) return;
  const ref: RecordRef = kind === "task" ? { kind, listId: path[marker + 1], id } : { kind, id };
  const target = targetOf(ref);
  if (!parseTarget(target)) return;
  const root = path.slice(0, end);
  return { ref, target, base, root, tail: path.slice(end) };
}

export type RecordRoute = NonNullable<ReturnType<typeof recordRoute>>;
