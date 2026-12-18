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
    normalize([x.title, x.description, x.kind === "task" ? x.listName : ""].join(" ")).includes(
      text,
    ),
  );
}

export function byDate(a: Item, b: Item) {
  return (a.dueDate ?? "z").localeCompare(b.dueDate ?? "z") || a.title.localeCompare(b.title);
}

export function tasksForToday(items: Item[], today: string) {
  return items
    .filter((item) => !item.completed && item.dueDate && item.dueDate <= today)
    .sort(byDate);
}
