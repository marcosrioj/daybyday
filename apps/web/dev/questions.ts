import type { Question, QuestionDraft } from "../src/shared/types/contracts";

function page<T>(items: T[], query: URLSearchParams) {
  const offset = Number(query.get("offset") || 0);
  const end = offset + Number(query.get("limit") || 25);
  return Response.json({ items: items.slice(offset, end), hasMore: end < items.length });
}

export function demoQuestions(today: string) {
  const rows: Question[] = [];
  function add(draft: QuestionDraft, source: string, at: string) {
    const id = crypto.randomUUID();
    rows.unshift({ ...draft, id, version: 1, source, createdUtc: at, updatedUtc: at });
    return id;
  }
  add(
    {
      question: "How should I group errands?",
      answer: "Group stops by neighbourhood. Keep one afternoon free for anything that comes up.",
      tags: ["errands", "planning"],
    },
    "api",
    today + "T14:00:00Z",
  );
  add(
    { question: "Which projects need a weekly review?", answer: null, tags: ["planning", "work"] },
    "web",
    today + "T15:00:00Z",
  );
  add(
    {
      question: "How much time should I leave between meetings?",
      answer:
        "Allow a 15-minute break for follow-up tasks. Ask before booking meetings back to back.",
      tags: ["meetings", "work"],
    },
    "mcp",
    today + "T16:00:00Z",
  );
  add(
    {
      question: "When do I prefer to do focused work?",
      answer:
        "Keep weekday mornings free until 11 a.m. Schedule calls after lunch whenever possible.",
      tags: ["focus", "work"],
    },
    "web",
    today + "T17:00:00Z",
  );
  return async (request: Request) => {
    const { pathname, searchParams: q } = new URL(request.url);
    const search = q.get("search")?.toLowerCase() ?? "";
    if (pathname === "/api/questions/tags") {
      const counts = new Map<string, number>();
      for (const { tags } of rows)
        for (const tag of tags)
          if (tag.includes(search)) counts.set(tag, (counts.get(tag) ?? 0) + 1);
      return page(
        [...counts].sort(([a], [b]) => a.localeCompare(b)).map(([tag, count]) => ({ tag, count })),
        q,
      );
    }
    if (request.method === "POST")
      return Response.json(add(await request.json(), "web", new Date().toISOString()), {
        status: 201,
      });
    if (pathname === "/api/questions") {
      const tag = q.get("tag")?.toLowerCase();
      return page(
        rows.filter(
          (row) =>
            (!tag || row.tags.includes(tag)) &&
            (q.get("unanswered") !== "true" || !row.answer) &&
            [row.question, row.answer].some((text) => text?.toLowerCase().includes(search)),
        ),
        q,
      );
    }
    const item = rows.find((row) => row.id === pathname.split("/").at(-1));
    if (!item) return Response.json({ errorCode: "question_not_found" }, { status: 404 });
    if (request.method === "GET") return Response.json(item);
    const update = request.method === "PUT" ? await request.json() : null;
    if (Number(update?.version ?? q.get("version")) !== item.version)
      return Response.json({ errorCode: "revision_conflict" }, { status: 409 });
    rows.splice(rows.indexOf(item), 1);
    if (update)
      rows.unshift({
        ...item,
        ...update,
        source: "web",
        version: Number(item.version) + 1,
        updatedUtc: new Date().toISOString(),
      });
    return Response.json(true);
  };
}
