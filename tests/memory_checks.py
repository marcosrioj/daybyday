"""Exercise DayByDay as the central memory of an assistant: the answer, the rules, the question and the required read."""

import json

from backup_checks import sql

SETTINGS = "mcp-access/settings"
RULES = {"rules": "Answer in French.\nKeep health out of DayByDay.", "askDays": 7}
VERSION = "2026-07-28"
# A read counts for one hour and by the name of the assistant, which is the same in every drill.
FORGET_READS = "UPDATE security.activity SET started_utc = started_utc - interval '2 hours'"


def error(result):
    assert result["isError"], result
    return json.loads(result["content"][1]["text"])


def check_memory(request, address, token, invoke, local):
    """The assistant was approved with a yes and may read and change questions and the planner."""
    bearer = {"Authorization": "Bearer " + token}

    # Only the browser session reads and saves the rules, and they hold no credential.
    assert request(SETTINGS) == {"rules": "", "askDays": 30}
    request(SETTINGS, 401, **bearer)
    request(SETTINGS, 401, RULES, method="PUT", **bearer)
    request(SETTINGS, 403, RULES, method="PUT")
    for invalid in ({"rules": "x" * 601}, {"rules": "password=fixture-secret"}, {"askDays": 8}):
        request(SETTINGS, 422, RULES | invalid, method="PUT", **local)
    assert request(SETTINGS, 200, RULES, method="PUT", **local)
    assert request(SETTINGS) == RULES
    change, *_ = request("activity?action=mcp_settings_update")["items"]
    assert change["source"] == "web" and change["target"] == "assistants"

    (connection,) = request("oauth/connections")["items"]
    assert connection["centralMemory"] is True and connection["centralMemoryAskedUtc"]
    answer = f"oauth/connections/{connection['id']}/central-memory"
    request(answer, 401, {"confirmed": False}, method="PUT", **bearer)
    request(answer, 403, {"confirmed": False}, method="PUT")

    # A write needs a read of the questions and answers. The planner's context alone does not count.
    sql(FORGET_READS)
    entry = {"question": "Which seat?", "answer": "**Aisle**", "tags": ["travel"]}
    create = {"entry": entry, "detail": "The user said which seat.", "idempotencyKey": "memory-1"}
    today = invoke("today_context", {"zone": "UTC"})["structuredContent"]["assistant"]
    # An assistant that shows none of the server's instructions still learns that the memory is encrypted.
    assert "encrypted in the database with a key of their own" in today.pop("encryption")
    assert today == {"centralMemory": True, "rules": RULES["rules"], "question": None}
    refused = error(invoke("question_create", create))
    assert refused["code"] == "CONTEXT_REQUIRED"
    assert refused["details"] == {"tool": "questions_list"}
    assert invoke("questions_list", {"search": "seat"})["structuredContent"]["items"] == []
    created = invoke("question_create", create)
    assert not created.get("isError"), created
    saved = created["structuredContent"]["result"]
    # The same question in other letters is the one that is there.
    again = invoke(
        "question_create",
        create | {"entry": entry | {"question": "WHICH SEAT?"}, "idempotencyKey": "memory-2"},
    )
    assert again["structuredContent"]["result"] == saved
    assert "Nothing was created" in json.dumps(again["content"])
    assert request("questions/" + saved + "?version=1", method="DELETE", **local)

    # A connection from before the question has no answer. It is asked once, and the form brings the answer back.
    sql("UPDATE security.oauth_grants SET central_memory = NULL, central_memory_asked_utc = NULL")

    def ask(answers=None):
        params = {
            "name": "today_context",
            "arguments": {"zone": "UTC"},
            "_meta": {
                "io.modelcontextprotocol/protocolVersion": VERSION,
                "io.modelcontextprotocol/clientInfo": {"name": "fixture", "version": "1"},
                "io.modelcontextprotocol/clientCapabilities": {"elicitation": {}},
            },
        }
        if answers:
            params["inputResponses"] = {"central_memory": answers}
        headers = {
            "MCP-Protocol-Version": VERSION,
            "Mcp-Method": "tools/call",
            "Mcp-Name": "today_context",
        }
        rpc = {"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": params}
        return request(address, 200, rpc, **bearer, **headers)["result"]

    form = ask()
    assert form["resultType"] == "input_required" and list(form["inputRequests"]) == [
        "central_memory"
    ]
    assert ask({"action": "decline"})["structuredContent"]["assistant"]["centralMemory"] is None
    settled = ask({"action": "accept", "content": {"answer": "no"}})
    assert settled["structuredContent"]["assistant"]["centralMemory"] is False
    # The memory is the user's choice again, so a write needs no read.
    sql(FORGET_READS)
    written = invoke("question_create", create | {"idempotencyKey": "memory-3"})
    assert not written.get("isError"), written
    path = "questions/" + written["structuredContent"]["result"]
    assert request(path + "?version=1", method="DELETE", **local)

    # A no is asked about again after the days the user chose, with what a yes would give them. A yes never is.
    assert "assistant" in ask()["structuredContent"]
    old = "UPDATE security.oauth_grants SET central_memory_asked_utc = now() - interval '{} days'"
    sql(old.format(RULES["askDays"] + 1))
    ((_, form),) = ask()["inputRequests"].items()
    assert "You said no before. With a yes," in form["params"]["message"]
    settled = ask({"action": "accept", "content": {"answer": "yes"}})
    assert settled["structuredContent"]["assistant"]["centralMemory"] is True
    sql(old.format(1000))
    assert ask()["structuredContent"]["assistant"]["centralMemory"] is True
    assert (
        error(invoke("question_create", create | {"idempotencyKey": "memory-4"}))["code"]
        == "CONTEXT_REQUIRED"
    )

    # Settings changes any answer.
    for confirmed in (False, True):
        assert request(answer, 200, {"confirmed": confirmed}, method="PUT", **local)
        assert request("oauth/connections")["items"][0]["centralMemory"] is confirmed
    # The newest events first. The approvals of the drills before this one follow them.
    events = [(row["event"], row["detail"]) for row in request("oauth/audit")["items"]]
    assert [event for event in events if event[0].startswith("memory_")][:7] == [
        ("memory_confirmed", "settings"),
        ("memory_declined", "settings"),
        ("memory_confirmed", "form"),
        ("memory_asked", "form"),
        ("memory_declined", "form"),
        ("memory_asked", "form"),
        ("memory_confirmed", "approval"),
    ]
    assert request(SETTINGS, 200, {"rules": "", "askDays": 30}, method="PUT", **local)
    print("Central memory answers, rules, forms and the required read passed.")
