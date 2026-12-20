import { describe, expect, it } from "vitest";
import {
  knowledgeActivity,
  knowledgeRoute,
  legacyQuestion,
  relatedDestination,
} from "../src/domains/questions/knowledge-route";
import { parseRoute } from "../src/shared/lib/route";

const question = "00000000-0000-4000-8000-000000000001";
const tag = "00000000-0000-4000-8000-000000000002";
const interaction = "00000000-0000-4000-8000-000000000003";

describe("question and tag navigation", () => {
  it.each([
    ["#/questions/view/" + question, "question", question, []],
    ["#/tags/view/" + tag, "tag", tag, []],
    [
      "#/activity/view/" + interaction + "/question/view/" + question,
      "question",
      question,
      ["view", interaction],
    ],
    ["#/activity/view/" + interaction + "/tag/view/" + tag, "tag", tag, ["view", interaction]],
    ["#/tags/view/" + tag + "/question/view/" + question, "question", question, ["view", tag]],
  ] as const)("retains the return point for %s", (hash, kind, id, base) => {
    const { page, path } = parseRoute(hash);
    for (const tail of [
      ["edit", "delete"],
      ["view", interaction],
      ["append", interaction],
    ]) {
      expect(knowledgeRoute(page, [...path, ...tail])).toMatchObject({
        ref: { kind, id },
        target: kind + "=" + id,
        base,
        root: path,
        tail,
      });
    }
  });

  it("uses stable IDs in both directions without repeatedly nesting related records", () => {
    const route = knowledgeRoute("questions", ["view", question])!;
    const related = relatedDestination("questions", route, "tag", tag);
    const nested = knowledgeRoute(related.page, related.path)!;
    expect(nested.target).toBe("tag=" + tag);
    expect(relatedDestination(related.page, nested, "question", question)).toMatchObject({
      page: "questions",
      path: route.root,
      back: true,
    });
    expect(legacyQuestion(["delete", question])).toEqual([...route.root, "delete"]);
    expect(legacyQuestion(["edit", question])).toEqual([...route.root, "edit"]);
  });

  it("links only exact compatible targets and rejects malformed paths", () => {
    expect(knowledgeActivity({ action: "question_get", target: "question=" + question })).toEqual({
      kind: "question",
      id: question,
    });
    expect(knowledgeActivity({ action: "tag_delete", target: "tag=" + tag })).toEqual({
      kind: "tag",
      id: tag,
    });
    expect(
      knowledgeActivity({ action: "question_tags", target: "question=" + question }),
    ).toBeUndefined();
    for (const target of [
      "tag=" + tag,
      "question=bad",
      "question=" + question + "=other",
      "question=" + question + " extra",
      "",
    ])
      expect(knowledgeActivity({ action: "question_update", target })).toBeUndefined();
    expect(knowledgeRoute("tags", ["view", "../settings"])).toBeUndefined();
    expect(knowledgeRoute("questions", ["view", "not-an-id"])).toBeUndefined();
    expect(knowledgeRoute("today", ["tag", "view", tag])).toBeUndefined();
    expect(legacyQuestion(["delete", "invalid"])).toBeUndefined();
  });
});
