import type { Page } from "../../shared/constants/app";
import type { Activity } from "../../shared/types/contracts";

type Kind = "question" | "tag";
const uuid = /^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i;
const record = {
  question: (id: string) => ["view", id],
  tag: (id: string) => ["tag", "view", id],
} as const;

// Tags are records of the Questions page: #/questions/tag/view/{tagId}.
export function knowledgePath(kind: Kind, id: string) {
  return record[kind](id);
}

export function knowledgeActivity({ action, target }: Pick<Activity, "action" | "target">) {
  if (!target) return;
  const [kind, id, ...rest] = target.split("=");
  if (
    ((kind === "question" && /^question_(get|create|update|delete)$/.test(action)) ||
      (kind === "tag" && /^tag_(update|delete)$/.test(action))) &&
    !rest.length &&
    uuid.test(id) &&
    id === id.toLowerCase()
  )
    return { kind, id } as const;
}

export function knowledgeRoute(page: Page, path: string[]) {
  const interaction = page === "activity" && path[0] === "view" && uuid.test(path[1]);
  const kind = interaction
    ? path[2]
    : page === "questions"
      ? path[0] === "tag"
        ? "tag"
        : "question"
      : null;
  if (kind !== "question" && kind !== "tag") return;
  const start = interaction ? 3 : kind === "tag" ? 1 : 0;
  if (path[start] !== "view" || !uuid.test(path[start + 1])) return;
  const end = start + 2;
  const related = kind === "question" ? "tag" : "question";
  const nested = path[end] === related && path[end + 1] === "view" && uuid.test(path[end + 2]);
  const length = nested ? end + 3 : end;
  const ref = { kind: nested ? related : kind, id: path[length - 1].toLowerCase() } as const;
  return {
    ref,
    target: ref.kind + "=" + ref.id,
    base: path.slice(0, nested ? end : interaction ? 2 : 0),
    parent: nested ? kind : undefined,
    root: path.slice(0, length),
    tail: path.slice(length),
  } as const;
}

export type KnowledgeRoute = NonNullable<ReturnType<typeof knowledgeRoute>>;

// Bound the trail to one related record, even when following a link back to the original.
export function relatedDestination(page: Page, route: KnowledgeRoute, kind: Kind, id: string) {
  if (!route.parent) return { page, path: [...route.root, kind, "view", id] };
  if (id === route.base.at(-1)) return { page, path: route.base, back: true };
  return { page: "questions" as const, path: knowledgePath(kind, id) };
}

export function legacyQuestion(path: string[]) {
  const [action, id] = path;
  if ((action === "edit" || action === "delete") && uuid.test(id))
    return ["view", id, action, ...path.slice(2)];
}
