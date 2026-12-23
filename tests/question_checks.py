"""Exercise Questions across the browser and the scoped MCP transport."""

import json
import uuid
from concurrent.futures import ThreadPoolExecutor
from threading import Barrier
from urllib.parse import urlencode


def tag_counts(page):
    items = page["items"]
    assert len({uuid.UUID(item["id"]) for item in items}) == len(items)
    return [(item["tag"], item["count"]) for item in items]


def check_tag_actions(request, browser):
    draft = {"question": "Where?", "answer": "At home.", "tags": ["a", "work", "b"]}
    first = request("questions", 201, draft, **browser)
    row = request("questions/" + first)
    (work,) = request("questions/tags?search=work")["items"]
    assert row["tagIds"][1] == work["id"]
    path = "questions/tags/" + work["id"]
    tag = request(path)
    assert tag == {**work, "revision": tag["revision"]}
    question_scope = {"DayByDay-Target": "question=" + first}
    (creation,) = request("activity", **question_scope)["items"]
    assert creation["action"] == "question_create" and creation["hasChanges"]
    assert "At home." not in json.dumps(creation)

    # The same words with other tags are the same question, so this one asks something else.
    assert request("questions", 201, {**draft, "question": " WHERE? "}, **browser) == first
    other = {**draft, "question": "Where now?", "tags": ["work"]}
    second = request("questions", 201, other, **browser)
    query = "questions?tagId=" + work["id"]
    assert {item["id"] for item in request(query)["items"]} == {first, second}
    assert not request(query + "&tag=other")["items"]
    request(path + "?revision=" + tag["revision"], 409, method="DELETE", **browser)
    request(path, 400, method="DELETE", **browser)
    current = request(path)
    assert current["count"] == 2 and current["revision"] != tag["revision"]
    rename = {"tag": " Office ", "revision": current["revision"]}
    request(path, 403, rename, method="PUT")
    request(path, 422, {**rename, "tag": "bad,tag"}, method="PUT", **browser)
    request(path, 409, {**rename, "tag": " A "}, method="PUT", **browser)
    assert request(path, 200, {**rename, "tag": "WORK"}, method="PUT", **browser)
    assert request(path) == current
    assert request(path, 200, rename, method="PUT", **browser)
    request(path, 409, rename, method="PUT", **browser)
    renamed = request(path)
    assert renamed["tag"] == "office" and renamed["count"] == 2
    updated = request("questions/" + first)
    assert updated["tagIds"] == row["tagIds"] and updated["tags"] == ["a", "office", "b"]
    assert updated["answer"] == row["answer"] and updated["version"] == 2
    assert updated["updatedUtc"] >= row["updatedUtc"] and updated["source"] == "web"
    assert request("questions/" + second)["version"] == 2
    request("questions/" + first, 409, {**draft, "version": 1}, method="PUT", **browser)

    # Same membership, newer question revision. The old deletion review is stale.
    second_edit = {**draft, "question": "Where else?", "tags": ["office"], "version": 2}
    assert request("questions/" + second, 200, second_edit, method="PUT", **browser)
    request(path + "?revision=" + renamed["revision"], 409, method="DELETE", **browser)
    assert request(path + "?revision=" + request(path)["revision"], method="DELETE", **browser)
    request(path, 404)
    assert request(query)["items"] == []
    after = request("questions/" + first)
    assert after["tags"] == ["a", "b"] and after["version"] == 3
    assert after["source"] == "web" and after["answer"] == row["answer"]
    assert request("questions/" + second)["tags"] == []
    tag_scope = {"DayByDay-Target": "tag=" + work["id"]}
    deleted, edited = request("activity", **tag_scope)["items"]
    assert [deleted["action"], edited["action"]] == ["tag_delete", "tag_update"]
    assert request("activity?interactionId=" + edited["id"])["items"][0]["changes"] == [
        {"field": "Tag", "before": "work", "after": "office"}
    ]
    for item in (first, second):
        # The newest entry is the deletion. The rename and the edit before it left their own.
        update, *_ = request(
            "activity?source=web&action=question_update&changesOnly=true",
            **{"DayByDay-Target": "question=" + item},
        )["items"]
        assert request("activity?interactionId=" + update["id"])["items"][0]["changes"] == [
            {"field": "Tag", "before": "office", "after": None}
        ]
    note = {"interactionId": edited["id"], "detail": "Reviewed the linked changes."}
    note_id = request("activity", 200, note, **browser)
    assert request("activity", **tag_scope)["items"][0]["id"] == note_id
    assert request("questions/" + first + "?version=3", method="DELETE", **browser)
    assert request("questions/" + second + "?version=4", method="DELETE", **browser)
    assert not request("questions/tags")["items"]


def check_shared_tags(request, browser):
    start = Barrier(2, timeout=10)

    def create(question, name):
        draft = {"question": question, "answer": None, "tags": [name, "team"]}
        start.wait()
        return "questions/" + request("questions", 201, draft, **browser)

    with ThreadPoolExecutor(max_workers=2) as workers:
        first, second = workers.map(create, ["When?", "Where?"], ["Planning", "planning"])
    assert tag_counts(request("questions/tags")) == [("planning", 2), ("team", 2)]
    original = request(second)
    assert original["tags"] == ["planning", "team"]
    draft = {"question": request(first)["question"], "tags": ["team", "planning"]}
    assert request(first, 200, {**draft, "version": 1}, method="PUT", **browser)
    updated = request(first)
    assert updated["answer"] is None and updated["tags"] == draft["tags"]
    assert request(first, 200, {**draft, "version": 2, "tags": []}, method="PUT", **browser)
    assert request(first)["tags"] == []
    assert request("questions?tag=team")["items"] == [{**original, "tagIds": None}]
    assert tag_counts(request("questions/tags?search=plan")) == [("planning", 1)]
    assert request(second + "?version=1", method="DELETE", **browser)
    assert request("questions/tags")["items"] == []
    assert request(first + "?version=3", method="DELETE", **browser)


def check_changes(request, invoke, source, action, item_id, expected):
    query = f"activity?source={source}&action={action}&changesOnly=true"
    scope = {"DayByDay-Target": "question=" + item_id}
    page = request(query, **scope)
    rows = page["items"]
    assert page["total"] == 1 and not page["hasMore"]
    assert len(rows) == 1 and rows[0]["hasChanges"] and not rows[0].get("changes")
    assert rows[0]["status"] == "succeeded"
    endpoint = "activity?interactionId=" + rows[0]["id"]
    assert request(endpoint, **scope)["items"] == [{**rows[0], "changes": expected}]
    result = invoke("activity_list", {"interactionId": rows[0]["id"]})
    assert not result.get("isError")
    assert all(
        text not in json.dumps(result, ensure_ascii=False)
        for field in expected
        for text in (field["before"], field["after"])
        if text and len(text) > 12
    )


def check_private_changes(request, invoke, browser):
    draft = {"question": "Temporary note", "answer": "password=old-fixture", "tags": []}
    item_id = request("questions", 201, draft, **browser)
    path = "questions/" + item_id
    # Version and timestamp changes alone must not appear as content edits.
    assert request(path, 200, {**draft, "version": 1}, method="PUT", **browser)
    updated = {**draft, "answer": "password=new-fixture", "version": 2}
    assert request(path, 200, updated, method="PUT", **browser)
    check_changes(
        request,
        invoke,
        "web",
        "question_update",
        item_id,
        [{"field": "Answer", "before": "[redacted]", "after": "[redacted]"}],
    )
    assert request(path + "?version=3", method="DELETE", **browser)


def check_questions(request, invoke, browser):
    draft = {
        "question": "When do we review the résumé?",
        "tags": [" Review ", "review", "Résumé", "Re\u0301sume\u0301"],
    }
    request("questions", 403, draft)
    request("questions", 422, {**draft, "tags": ["bad,tag"]}, **browser)
    request("questions", 422, {**draft, "question": "   "}, **browser)
    request("questions", 422, {**draft, "answer": "x" * 8001}, **browser)
    request("questions?limit=101", 422)
    request("questions/tags?offset=-1", 422)
    request("questions", 400, {**draft, "source": "web"}, **browser)
    id = str(uuid.UUID(request("questions", 201, draft, **browser)))
    path = "questions/" + id
    initial = request(path)
    assert initial["version"] == 1 and initial["source"] == "web"
    assert initial["answer"] is None and initial["tags"] == ["review", "résumé"]

    query = "questions?" + urlencode({"tag": "REVIEW", "search": "RÉSUMÉ", "unanswered": "true"})
    assert request(query)["items"] == [{**initial, "tagIds": None}]
    assert not request("questions?tag=rev")["items"]
    assert request("questions/tags?limit=1")["hasMore"]
    assert tag_counts(request("questions/tags?" + urlencode({"search": "RÉ"}))) == [("résumé", 1)]

    change = {**draft, "version": 1, "answer": "Reserve 25% of the Friday session."}
    assert request(path, 200, change, method="PUT", **browser)
    request(path, 409, change, method="PUT", **browser)
    request(path, 400, method="DELETE", **browser)
    request(path + "?version=1", 409, method="DELETE", **browser)
    assert not request(query)["items"]
    revised = request(path)
    assert revised["version"] == 2 and revised["source"] == "web"
    assert revised["createdUtc"] == initial["createdUtc"]
    assert revised["updatedUtc"] >= initial["updatedUtc"]

    def tool(name, **args):
        result = invoke(name, args)
        assert not result.get("isError"), name
        value = result["content"][0]["text"]
        try:
            return json.loads(value)
        except json.JSONDecodeError:
            return value

    assert tool("question_get", id=id) == revised
    listed = {**revised, "tagIds": None}
    assert tool("questions_list", tag="review", search="FRIDAY")["items"] == [listed]
    assert tag_counts(tool("question_tags", search="rev")) == [("review", 1)]
    title = "Which reminders take priority?"
    entry = {"question": title, "answer": None, "tags": ["review"]}
    second_id = str(
        uuid.UUID(tool("question_create", entry=entry, detail="Save a requested follow-up."))
    )
    assert tag_counts(request("questions/tags?search=REV")) == [("review", 2)]
    page = request("questions?limit=1")
    assert page["hasMore"] and page["total"] == 2 and len(page["items"]) == 1
    # An offset past the end keeps the real total so a client can step back to the last page.
    assert request("questions?limit=1&offset=5") == {"items": [], "hasMore": False, "total": 2}
    assert request("questions?unanswered=true")["total"] == 1
    names = [row["question"] for row in request("questions?sort=name")["items"]]
    assert names == sorted(names, key=str.lower) and len(names) == 2
    assert request("questions?sort=unanswered")["items"][0]["answer"] is None
    request("questions?sort=oldest", 422)
    request("questions?updatedFrom=2026-01-02T00:00:00Z&updatedBefore=2026-01-01T00:00:00Z", 422)
    counted = request("questions/tags?limit=1&sort=count")
    assert counted["total"] == 2 and counted["hasMore"]
    assert [(row["tag"], row["count"]) for row in counted["items"]] == [("review", 2)]
    assert request("questions/tags?limit=1&offset=1&sort=count")["items"][0]["tag"] == "résumé"
    request("questions/tags?sort=updated", 422)
    assert request("questions?limit=1&offset=1")["items"] == [listed]
    assert request("questions?search=%25")["items"] == [listed]
    assert not request("questions?search=_")["items"]
    second = request("questions/" + second_id)
    assert second["source"] == "mcp" and second["version"] == 1
    assert second["agent"] == "Synthetic assistant"
    assert tool(
        "question_update",
        id=second_id,
        entry={**entry, "version": 1, "answer": "Scheduled reminders first."},
        detail="Record the answer.",
    )
    assert request("questions/" + second_id)["version"] == 2
    assert tool(
        "question_delete", id=second_id, version=2, detail="Remove the disposable follow-up."
    )
    request("questions/" + second_id, 404)
    assert request(path + "?version=2", method="DELETE", **browser)
    request(path, 404)
    assert request("questions/tags")["items"] == []
    logged = request("activity?source=mcp&action=question_create")["items"]
    assert logged[0]["status"] == "succeeded" and second_id in logged[0]["target"]
    assert title not in json.dumps(logged)
    check_changes(
        request,
        invoke,
        "web",
        "question_update",
        id,
        [
            {"field": "Answer", "before": None, "after": change["answer"]},
        ],
    )
    check_changes(
        request,
        invoke,
        "mcp",
        "question_update",
        second_id,
        [
            {"field": "Answer", "before": None, "after": "Scheduled reminders first."},
        ],
    )
    check_changes(
        request,
        invoke,
        "mcp",
        "question_delete",
        second_id,
        [
            {"field": "Question", "before": title, "after": None},
            {"field": "Answer", "before": "Scheduled reminders first.", "after": None},
            {"field": "Tags", "before": "review", "after": None},
        ],
    )
    check_changes(
        request,
        invoke,
        "web",
        "question_delete",
        id,
        [
            {"field": "Question", "before": draft["question"], "after": None},
            {"field": "Answer", "before": change["answer"], "after": None},
            {"field": "Tags", "before": "review, résumé", "after": None},
        ],
    )
    check_private_changes(request, invoke, browser)
    check_shared_tags(request, browser)
    check_tag_actions(request, browser)
    print("Question filters, tags, provenance, version conflicts, scoped MCP and history passed.")
