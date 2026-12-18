import type { Entry, Item, TaskList, TaskPage } from "../../shared/types/contracts";

export function createItem(list: TaskList, day: string | null, title = ""): Item {
  return {
    kind: "task",
    id: "",
    etag: "",
    listId: list.id,
    listName: list.title,
    title,
    description: "",
    dueDate: day,
    completed: false,
    parentId: null,
    deadline: null,
    webLink: null,
    updatedUtc: null,
    completedUtc: null,
    links: [],
    readOnly: false,
  };
}

export function taskItems(page: TaskPage): Item[] {
  const names = new Map(page.lists.map((list) => [list.id, list.title]));
  return page.tasks.map((task) => ({
    ...task,
    kind: "task",
    listName: names.get(task.listId) ?? "",
  }));
}

export function search<T extends Entry>(items: T[], query: string) {
  const normalize = (value: string) =>
    value
      .normalize("NFD")
      .replace(/\p{Diacritic}/gu, "")
      .toLowerCase();
  const text = normalize(query.trim());
  return items.filter((x) =>
    normalize(
      [x.title, x.description, x.kind === "task" ? x.listName : x.location].join(" "),
    ).includes(text),
  );
}

// The next action is the earlier of the planned date and the hard deadline.
export function actionDate(item: Item) {
  const { dueDate, deadline } = item;
  if (!dueDate) return deadline ?? null;
  return deadline && deadline < dueDate ? deadline : dueDate;
}

export function isOverdue(item: Item, today: string) {
  const date = actionDate(item);
  return !item.completed && date !== null && date < today;
}

export function byDate(a: Item, b: Item) {
  return (
    (actionDate(a) ?? "z").localeCompare(actionDate(b) ?? "z") || a.title.localeCompare(b.title)
  );
}

export function tasksForToday(items: Item[], today: string) {
  return items
    .filter((item) => {
      const day = actionDate(item);
      return !item.completed && day && day <= today;
    })
    .sort(byDate);
}
