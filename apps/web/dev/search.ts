import type { CalendarRecord, Question, Schema, TaskRecord } from "../src/shared/types/contracts";

type Named<T> = Partial<T> & { id: string; title: string };
type Records = {
  tasks: Named<TaskRecord>[];
  events: Named<CalendarRecord>[];
  questions: Question[];
};
type Row = {
  id: string;
  title: string;
  date?: string | null;
  texts: (string | null | undefined)[];
};

const fold = (text: string) =>
  text
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase();

// The text around the match, as the server cuts it.
function excerpt(text: string, term: string) {
  const line = text.replace(/\s+/g, " ").trim();
  const at = fold(line).indexOf(fold(term));
  const start = Math.max(0, at - 60);
  const end = at + term.length + 100;
  return (start ? "…" : "") + line.slice(start, end) + (end < line.length ? "…" : "");
}

// What GET /api/overview/search finds in sample records. Open tasks come first.
export function demoSearch(url: URL, records: Records) {
  const types = url.searchParams.getAll("types");
  const wanted = <T>(type: keyof Records, rows: T[]) =>
    !types.length || types.includes(type) ? rows : [];
  const tasks = wanted("tasks", records.tasks);
  const events = wanted("events", records.events);
  const questions = wanted("questions", records.questions);
  const query = url.searchParams.get("query")!.trim();
  const limit = Number(url.searchParams.get("limit") ?? 10);
  const matches = (text?: string | null) => !!text && fold(text).includes(fold(query));
  function hits(rows: Row[]): Schema["SearchHitDto"][] {
    return rows
      .filter(({ title, texts }) => [title, ...texts].some(matches))
      .slice(0, limit)
      .map(({ id, title, date = null, texts }) => ({
        id,
        title,
        date,
        snippet: excerpt(texts.find(matches) ?? title, query),
      }));
  }
  return {
    query,
    tasks: hits(
      [...tasks]
        .sort((a, b) => Number(a.completed) - Number(b.completed))
        .map((row) => ({ ...row, date: row.dueDate, texts: [row.description] })),
    ),
    events: hits(
      events.map((row) => ({ ...row, date: row.dueDate, texts: [row.description, row.location] })),
    ),
    questions: hits(
      questions.map((row) => ({
        id: row.id,
        title: row.question,
        date: row.updatedUtc,
        texts: [row.answer],
      })),
    ),
    email: [],
    skipped: ["email"],
    unavailable: [],
  } satisfies Schema["SearchEverythingDto"];
}
