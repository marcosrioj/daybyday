"""Exercise Questions across the local browser, local scripts and the scoped MCP transport."""

import json
import uuid
from concurrent.futures import ThreadPoolExecutor
from threading import Barrier
from urllib.parse import urlencode


def check_shared_tags(request, bearer):
    start = Barrier(2, timeout=10)

    def create(name):
        draft = {"question": f"How to schedule {name}?", "answer": None, "tags": [name, "team"]}
        start.wait()
        return "questions/" + request("questions", 201, draft, **bearer)

    with ThreadPoolExecutor(max_workers=2) as workers:
        first, second = workers.map(create, ["Planning", "planning"])
    assert request("questions/tags")["items"] == [
        {"tag": "planning", "count": 2},
        {"tag": "team", "count": 2},
    ]
    original = request(second)
    assert original["tags"] == ["planning", "team"]
    draft = {"question": request(first)["question"], "answer": None, "tags": ["team", "planning"]}
    assert request(first, 200, {**draft, "version": 1}, method="PUT", **bearer)
    assert request(first)["tags"] == draft["tags"]
    assert request(first, 200, {**draft, "version": 2, "tags": []}, method="PUT", **bearer)
    assert request(first)["tags"] == []
    assert request("questions?tag=team")["items"] == [original]
    assert request("questions/tags?search=plan")["items"] == [{"tag": "planning", "count": 1}]
    assert request(second + "?version=1", method="DELETE", **bearer)
    assert request("questions/tags")["items"] == []
    assert request(first + "?version=3", method="DELETE", **bearer)


def check_changes(request, invoke, bearer, source, action, item_id, expected):
    query = f"activity?source={source}&action={action}&changesOnly=true"
    scope = {"DayByDay-Target": "question=" + item_id}
    rows = request(query, **scope)
    assert len(rows) == 1 and rows[0]["hasChanges"] and not rows[0].get("changes")
    assert rows[0]["status"] == "succeeded"
    endpoint = "activity?interactionId=" + rows[0]["id"]
    assert request(endpoint, **bearer, **scope) == rows
    assert request(endpoint) == [{**rows[0], "changes": expected}]
    result = invoke("activity_list", {"interactionId": rows[0]["id"]})
    assert not result.get("isError")
    assert all(
        text not in json.dumps(result, ensure_ascii=False)
        for field in expected
        for text in (field["before"], field["after"])
        if text and len(text) > 12
    )


def check_private_changes(request, invoke, browser, bearer):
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
        bearer,
        "web",
        "question_update",
        item_id,
        [{"field": "Answer", "before": "[redacted]", "after": "[redacted]"}],
    )
    assert request(path + "?version=3", method="DELETE", **browser)


def check_questions(request, invoke, browser, bearer):
    draft = {
        "question": "When do we review the résumé?",
        "answer": None,
        "tags": [" Review ", "review", "Résumé", "Re\u0301sume\u0301"],
    }
    request("questions", 403, draft)
    request("questions", 422, {**draft, "tags": ["bad,tag"]}, **browser)
    request("questions", 422, {**draft, "question": "   "}, **browser)
    request("questions", 422, {**draft, "answer": "x" * 8001}, **browser)
    request("questions?limit=101", 422)
    request("questions/tags?offset=-1", 422)
    request("questions", 400, {**draft, "source": "web"}, **bearer)
    id = str(uuid.UUID(request("questions", 201, draft, **browser)))
    path = "questions/" + id
    initial = request(path, **bearer)
    assert initial["version"] == 1 and initial["source"] == "web"
    assert initial["answer"] is None and initial["tags"] == ["review", "résumé"]

    query = "questions?" + urlencode({"tag": "REVIEW", "search": "RÉSUMÉ", "unanswered": "true"})
    assert request(query)["items"] == [initial]
    assert not request("questions?tag=rev")["items"]
    assert request("questions/tags?limit=1")["hasMore"]
    assert request("questions/tags?" + urlencode({"search": "RÉ"}))["items"] == [
        {"tag": "résumé", "count": 1}
    ]

    change = {**draft, "version": 1, "answer": "Reserve 25% of the Friday session."}
    assert request(path, 200, change, method="PUT", **bearer)
    request(path, 409, change, method="PUT", **browser)
    request(path, 400, method="DELETE", **bearer)
    request(path + "?version=1", 409, method="DELETE", **bearer)
    assert not request(query)["items"]
    revised = request(path)
    assert revised["version"] == 2 and revised["source"] == "api"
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
    assert tool("questions_list", tag="review", search="FRIDAY")["items"] == [revised]
    assert tool("question_tags", search="rev")["items"] == [{"tag": "review", "count": 1}]
    title = "Which reminders take priority?"
    entry = {"question": title, "answer": None, "tags": ["review"]}
    second_id = str(
        uuid.UUID(tool("question_create", entry=entry, detail="Save a requested follow-up."))
    )
    assert request("questions/tags?search=REV")["items"] == [{"tag": "review", "count": 2}]
    assert request("questions?limit=1")["hasMore"]
    assert request("questions?limit=1&offset=1")["items"] == [revised]
    assert request("questions?search=%25")["items"] == [revised]
    assert not request("questions?search=_")["items"]
    second = request("questions/" + second_id)
    assert second["source"] == "mcp" and second["version"] == 1
    assert tool(
        "question_update",
        id=second_id,
        entry={**entry, "version": 1, "answer": "Scheduled reminders first."},
        detail="Record the owner's answer.",
    )
    assert request("questions/" + second_id)["version"] == 2
    assert tool(
        "question_delete", id=second_id, version=2, detail="Remove the disposable follow-up."
    )
    request("questions/" + second_id, 404)
    assert request(path + "?version=2", method="DELETE", **browser)
    request(path, 404)
    assert request("questions/tags")["items"] == []
    logged = request("activity?source=mcp&action=question_create", **bearer)
    assert logged[0]["status"] == "succeeded" and second_id in logged[0]["target"]
    assert title not in json.dumps(logged)
    check_changes(
        request,
        invoke,
        bearer,
        "api",
        "question_update",
        id,
        [
            {"field": "Answer", "before": None, "after": change["answer"]},
        ],
    )
    check_changes(
        request,
        invoke,
        bearer,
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
        bearer,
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
        bearer,
        "web",
        "question_delete",
        id,
        [
            {"field": "Question", "before": draft["question"], "after": None},
            {"field": "Answer", "before": change["answer"], "after": None},
            {"field": "Tags", "before": "review, résumé", "after": None},
        ],
    )
    check_private_changes(request, invoke, browser, bearer)
    check_shared_tags(request, bearer)
    print("Question filters, tags, provenance, version conflicts, scoped MCP and REST passed.")
