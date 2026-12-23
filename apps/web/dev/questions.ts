import type { Question, QuestionDraft, Schema, TagDetails } from "../src/shared/types/contracts";
import type { demoActivity } from "./activity";
import { demoBatch, demoOperations } from "./operations";

type NormalizedDraft = Required<QuestionDraft>;

function page<T>(items: T[], query: URLSearchParams) {
  const offset = Number(query.get("offset") || 0);
  const end = offset + Number(query.get("limit") || 25);
  return Response.json({
    items: items.slice(offset, end),
    hasMore: end < items.length,
    total: items.length,
  });
}

function failure(status: number, errorCode: string) {
  return Response.json({ errorCode }, { status });
}

function normalize(tag: unknown) {
  return typeof tag === "string" ? tag.trim().normalize().toLowerCase() : "";
}

function valid(tag: string) {
  return tag.length <= 48 && /^[\p{L}\p{Nd} ._-]+$/u.test(tag);
}

function fields(row: NormalizedDraft) {
  return { Question: row.question, Answer: row.answer, Tags: row.tags.join(", ") || null };
}

export function demoQuestions(
  today: string,
  record: ReturnType<typeof demoActivity>["recordChange"],
) {
  const rows: Question[] = [];
  const directory = new Map<string, TagDetails>();
  // Only the sample records should reopen at the same addresses after a demo reload.
  let sample = 0;
  let newId = () => "00000001-0000-4000-8000-" + String(++sample).padStart(12, "0");

  // A linked question edit changes the reviewed revision even when its tags stay the same.
  function sync(previous: string[], next: string[]) {
    for (const tag of new Set([...previous, ...next])) {
      const existing = directory.get(tag);
      const count =
        Number(existing?.count ?? 0) + Number(next.includes(tag)) - Number(previous.includes(tag));
      if (count === 0) directory.delete(tag);
      else
        directory.set(tag, {
          id: existing?.id ?? newId(),
          tag,
          count,
          revision: crypto.randomUUID(),
        });
    }
  }

  function add(draft: NormalizedDraft, source: string, at: string) {
    const id = newId();
    rows.unshift({
      ...draft,
      id,
      version: 1,
      source,
      agent: source === "mcp" ? "Claude" : null,
      createdUtc: at,
      updatedUtc: at,
    });
    sync([], draft.tags);
    return id;
  }
  function replace(item: Question, draft?: NormalizedDraft, updatedUtc = new Date().toISOString()) {
    rows.splice(rows.indexOf(item), 1);
    if (draft)
      rows.unshift({
        ...item,
        ...draft,
        source: "web",
        agent: null,
        version: Number(item.version) + 1,
        updatedUtc,
      });
    sync(item.tags, draft?.tags ?? []);
  }

  add(
    {
      question: "How should I group errands?",
      answer: "Group stops by neighbourhood. Keep one afternoon free for anything that comes up.",
      tags: ["errands", "planning"],
    },
    "web",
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
  newId = () => crypto.randomUUID();

  function changeTag(item: TagDetails, name: string | null) {
    if (name === item.tag) return Response.json(true);
    if (name !== null && !valid(name)) return failure(422, "invalid_tags");
    if (name !== null && directory.has(name)) return failure(409, "tag_exists");
    const before = { Tag: item.tag };
    const after = { Tag: name };
    const linked = rows.filter((row) => row.tags.includes(item.tag));
    const updatedUtc = new Date().toISOString();
    if (name !== null) directory.set(name, { ...item, tag: name, count: 0 });
    record(name === null ? "tag_delete" : "tag_update", "tag=" + item.id, before, after);
    for (const row of linked.reverse()) {
      const tags =
        name === null
          ? row.tags.filter((tag) => tag !== item.tag)
          : row.tags.map((tag) => (tag === item.tag ? name : tag));
      replace(row, { ...row, tags }, updatedUtc);
      record("question_update", "question=" + row.id, before, after);
    }
    return Response.json(true);
  }

  // The web only edits questions together, so each one is still there to put back.
  const operations = demoOperations(
    () => new Map(rows.map((row) => [row.id, row])),
    (id, before) => {
      const { question, answer, tags } = before!;
      replace(
        rows.find((row) => row.id === id)!,
        { question, answer, tags },
      );
    },
  );

  return async function handle(request: Request): Promise<Response> {
    const { pathname, searchParams: q } = new URL(request.url);
    const { method } = request;
    if (pathname === "/api/planning/history/undo") return operations.undo(q.get("operation"));
    if (pathname === "/api/questions/batch" && method === "PUT") {
      const items: Schema["QuestionBatchUpdateItemDto"][] = await request.json();
      return operations.change(() =>
        demoBatch(items, ({ id, entry }) =>
          handle(
            new Request(new URL("/api/questions/" + id, request.url), {
              method,
              body: JSON.stringify(entry),
            }),
          ),
        ),
      );
    }
    const body = method === "PUT" || method === "POST" ? await request.json() : null;
    const search = q.get("search")?.toLowerCase() ?? "";
    const id = pathname.split("/").at(-1);
    if (pathname === "/api/questions/tags") {
      if (method !== "GET") return failure(405, "method_not_allowed");
      const byCount = q.get("sort") === "count";
      return page(
        [...directory.values()]
          .filter(({ tag }) => tag.includes(search))
          .sort((a, b) =>
            byCount && a.count !== b.count
              ? Number(b.count) - Number(a.count)
              : a.tag.localeCompare(b.tag),
          )
          .map(({ id, tag, count }) => ({ id, tag, count })),
        q,
      );
    }
    if (pathname.startsWith("/api/questions/tags/")) {
      const item = [...directory.values()].find((tag) => tag.id === id);
      if (!item) return failure(404, "tag_not_found");
      if (method === "GET") return Response.json(item);
      if (method !== "PUT" && method !== "DELETE") return failure(405, "method_not_allowed");
      const revision = method === "PUT" ? body?.revision : q.get("revision");
      if (revision !== item.revision) return failure(409, "revision_conflict");
      return changeTag(item, method === "PUT" ? normalize(body.tag) : null);
    }
    let draft: NormalizedDraft | undefined;
    if (method === "PUT" || method === "POST") {
      if (!Array.isArray(body?.tags) || body.tags.length > 12) return failure(422, "invalid_tags");
      const tags = [...new Set<string>(body.tags.map(normalize))];
      if (!tags.every(valid)) return failure(422, "invalid_tags");
      draft = { question: body.question, answer: body.answer?.trim() || null, tags };
    }
    if (pathname === "/api/questions") {
      if (method === "POST" && draft) {
        const id = add(draft, "web", new Date().toISOString());
        record("question_create", "question=" + id);
        return Response.json(id, { status: 201 });
      }
      if (method !== "GET") return failure(405, "method_not_allowed");
      const tag = normalize(q.get("tag"));
      const tagId = q.get("tagId");
      const sort = q.get("sort");
      const matching = rows.filter(
        (row) =>
          (!tag || row.tags.includes(tag)) &&
          (!tagId || row.tags.some((name) => directory.get(name)?.id === tagId)) &&
          (q.get("unanswered") !== "true" || !row.answer) &&
          (!q.get("updatedFrom") || row.updatedUtc >= q.get("updatedFrom")!) &&
          (!q.get("updatedBefore") || row.updatedUtc < q.get("updatedBefore")!) &&
          [row.question, row.answer].some((text) => text?.toLowerCase().includes(search)),
      );
      // Rows are already newest first, and a stable sort keeps that order inside each group.
      if (sort === "name") matching.sort((a, b) => a.question.localeCompare(b.question, "en-CA"));
      if (sort === "unanswered") matching.sort((a, b) => Number(!!a.answer) - Number(!!b.answer));
      return page(matching, q);
    }
    const item = rows.find((row) => row.id === id);
    if (!item) return failure(404, "question_not_found");
    if (method === "GET")
      return Response.json({
        ...item,
        tagIds: item.tags.map((tag) => directory.get(tag)!.id),
      } satisfies Question);
    if (method !== "PUT" && method !== "DELETE") return failure(405, "method_not_allowed");
    if (Number(draft ? body.version : q.get("version")) !== item.version)
      return failure(409, "revision_conflict");
    replace(item, draft);
    record(
      draft ? "question_update" : "question_delete",
      "question=" + id,
      fields(item),
      draft ? fields(draft) : {},
    );
    return Response.json(true);
  };
}
