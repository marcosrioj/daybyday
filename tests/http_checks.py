"""Runs only against the test instance, using a per-run CA."""

import http.client
import json
import os
import ssl
import subprocess
import sys
import time
import uuid
from http.cookies import SimpleCookie
from pathlib import Path

TASKS = "planning/tasks"

root = Path(os.environ["tmp"])
origin = "https://localhost:7443"
debug_mode = sys.argv[1:] == ["debug"]
tls = ssl.create_default_context(cafile=root / "ca.crt")
phrase = "DBD-SYNTHETIC 12 Zebra ! temporary"
cookies = {}
csrf = ""


def call(path, body=None, status=200, *, method=None, anon=False, extra=None, bearer=None):
    headers = {"Origin": origin, "Content-Type": "application/json", "X-CSRF": csrf}
    if debug_mode:
        # Keep the canonical HTTPS authority while using the isolated Debug listener.
        headers["Host"] = "localhost:7443"
    if not anon:
        headers["Cookie"] = "; ".join(f"{name}={value}" for name, value in cookies.items())
    if bearer:
        headers.update(
            Authorization="Bearer " + bearer, Accept="application/json, text/event-stream"
        )
        headers["MCP-Protocol-Version"] = "2025-11-25"
    headers.update(extra or {})
    connection = http.client.HTTPSConnection(
        "localhost", 17443 if debug_mode else 7443, context=tls, timeout=600 if debug_mode else 15
    )
    connection.request(
        method or ("GET" if body is None else "POST"),
        "/api/" + path,
        None if body is None else json.dumps(body),
        headers,
    )
    response = connection.getresponse()
    if not anon:
        for key, value in response.getheaders():
            if key.lower() == "set-cookie":
                for name, item in SimpleCookie(value).items():
                    assert item["secure"] and item["httponly"]
                    cookies[name] = item.value
    data = response.read().decode()
    connection.close()
    assert response.status == status, (path, response.status, status)
    if status >= 400:
        error = json.loads(data)
        assert set(error) == {"errorCode", "messageError", "data"}
        assert error["errorCode"] == error["messageError"] and error["errorCode"]
        assert uuid.UUID(error["data"]["correlation"])
        assert "DBD-SYNTHETIC" not in data
        return None
    if data.startswith("event:") or data.startswith("data:"):
        data = next(line[5:] for line in data.splitlines() if line.startswith("data:"))
    return json.loads(data) if data else None


def session():
    global csrf
    state = call("session")
    csrf = state["csrf"]
    return state


def rpc(name, params, token, status=200):
    return call(
        "mcp",
        dict(jsonrpc="2.0", id=1, method=name, params=params),
        status,
        anon=True,
        bearer=token,
    )


def connector(token, status, *, path="/api/mcp", method="POST", override=None):
    # Simulate cloudflared on a second loopback listener. No external connection.
    headers = {
        "Host": "mcp.example.com",
        "CF-Connecting-IP": "192.0.2.10",
        "X-Forwarded-Proto": "https",
        "Authorization": "Bearer " + token,
        "Content-Type": "application/json",
        "Accept": "application/json, text/event-stream",
        "MCP-Protocol-Version": "2025-11-25",
    }
    headers.update(override or {})
    connection = http.client.HTTPConnection("127.0.0.1", 8081, timeout=10)
    connection.request(
        method, path, json.dumps(dict(jsonrpc="2.0", id=2, method="tools/list", params={})), headers
    )
    response = connection.getresponse()
    data = response.read()
    connection.close()
    assert response.status == status, (path, response.status, status)
    if status == 401:
        assert response.getheader("WWW-Authenticate") == 'Bearer realm="DayByDay"'
    if status == 200:
        assert b"today_get" in data and b"item_create" not in data
    else:
        assert b"today_get" not in data and b"DBD-SYNTHETIC" not in data


def check_locked_session():
    assert not session()["unlocked"]
    call(TASKS, status=401)
    call("planning/calendar?from=2026-12-01&to=2026-12-03&zone=UTC", status=401)
    call("session", extra={"Host": "evil.example"}, status=403)
    call("session", extra={"Origin": "https://evil.example"}, status=403)
    call("session/unlock", {}, 403, extra={"X-CSRF": "wrong"})


def prepare_rotation():
    # Exercise keyset paging over both UUIDs and versions during rotation and verification.
    call("session/unlock", dict(passphrase=phrase))
    session()
    for index in range(33):
        item = dict(id=str(uuid.uuid4()), title=f"DBD-SYNTHETIC rotation {index}")
        call(TASKS, item, 201)
    for version in range(1, 34):
        item.update(version=version, title=f"DBD-SYNTHETIC revision {version}")
        call(TASKS + "/" + item["id"], item, method="PUT")
    call("session/lock", {})
    print("Multi-page items and revisions ready for rotation")


def check_recovered_session():
    call("session/unlock", dict(passphrase=(root / "recovered-phrase").read_text().strip()))
    assert session()["unlocked"]
    assert any(x["priority"] == 2 and "DBD-SYNTHETIC" in x["title"] for x in call(TASKS))
    assert all(r["paused"] for r in call("automation/routines"))
    assert all(
        r["status"] in ["completed", "cancelled", "failed", "rejected"]
        for r in call("automation/runs")
    )
    assert not call("mcp-access")["enabled"]
    print("Restored content through new owner session, no old jobs OK")


def check_planning():
    item = dict(
        id=str(uuid.uuid4()), title="DBD-SYNTHETIC <script>bad()</script>", dueDate="2020-01-01"
    )
    call(TASKS, {**item, "unknown": True}, 400)
    for retired in ("note", "event"):
        call(TASKS, {**item, "kind": retired}, 422)
    call(TASKS, {**item, "version": 1}, 422)
    call(TASKS + "?limit=201", status=422)
    call(TASKS + "/" + item["id"], {**item, "version": 1}, 404, method="PUT")
    assert call(TASKS, item, 201) == call(TASKS, item, 201)
    assert len(call(TASKS)) == 1
    row = call(TASKS)[0]
    assert row["kind"] == "task"
    for retired in ("note", "event"):
        call(TASKS + "/" + row["id"], {**row, "kind": retired}, 422, method="PUT")
    row.update(priority=2)
    url = TASKS + "/" + row["id"]
    call(url, row, method="PUT")
    call(url, row, 409, method="PUT")
    assert call(url + "/history")[0]["priority"] == 0
    today = call("planning/today")
    assert today["overdue"] == 1 and "appointments" not in today
    assert call("operations/backups", {}, 202)
    assert call("operations/backups")["items"][0]["status"] == "queued"


def registration_request():
    return dict(
        bootstrap=(root / "bootstrap").read_text(),
        passphrase=phrase,
        recoveryKey=(root / "kit/key").read_text().strip(),
    )


def debug_tasks():
    while True:
        try:
            action = input("Press Enter to create and read a sample task, or q to stop: ")
        except EOFError:
            return
        if action.strip().lower() == "q":
            return
        state = session()
        if not state["initialized"]:
            call("session/setup", registration_request())
        elif not state["unlocked"]:
            call("session/unlock", dict(passphrase=phrase))
        assert session()["unlocked"]
        if os.environ.get("DAY_EXPORT_SCHEMA"):
            check_openapi()
        task = dict(id=str(uuid.uuid4()), title="DBD-SYNTHETIC debug task")
        call(TASKS, task, 201)
        assert any(row["id"] == task["id"] for row in call(TASKS + "?limit=200"))
        print("Sample task created and read through the Debug host.")


def check_first_unlock():
    registration = registration_request()
    initial_key = call("session/setup", registration)
    assert (
        isinstance(initial_key, str)
        and len(initial_key) == 64
        and initial_key not in cookies.values()
    )
    assert session()["unlocked"]
    call(TASKS, status=401, anon=True)
    check_disconnected_calendar()
    check_planning()

    profile = call("mcp-access")
    assert (
        profile["enabled"] and profile["scopes"] == ["today:read"] and profile["expiresUtc"] is None
    )
    assert initial_key not in json.dumps(profile)
    assert [tool["name"] for tool in rpc("tools/list", {}, initial_key)["result"]["tools"]] == [
        "today_get"
    ]
    summary = json.dumps(
        rpc("tools/call", dict(name="today_get", arguments={}), initial_key)["result"]
    )
    assert "overdue" in summary and "DBD-SYNTHETIC" not in summary
    for name in ("items_list", "item_create", "routines_list", "run_request"):
        rpc("tools/call", dict(name=name, arguments={}), initial_key, 403)
    call("session/lock", {})
    rpc("tools/list", {}, initial_key, 401)
    assert call("session/unlock", dict(passphrase=phrase)) is True
    session()
    assert call("mcp-access") == profile
    rpc("tools/list", {}, initial_key)
    assert change_mcp_key([], profile["keyId"]) == ""
    rpc("tools/list", {}, initial_key, 401)
    call("session/setup", registration, 401)
    assert not call("mcp-access")["enabled"]
    print("Initial MCP key, daily status permissions, lock, revocation and setup replay OK")
    print("HTTPS, CSRF, isolation, idempotency, history, optimistic concurrency OK")


def check_disconnected_calendar():
    tasks = "planning/google-tasks"
    assert call(tasks) == {"connected": False, "lists": [], "tasks": []}
    call(
        tasks,
        dict(listId="@default", title="DBD-SYNTHETIC", description="", completed=False),
        status=422,
    )
    path = "planning/calendar"
    page = call(path + "?from=2026-12-01&to=2026-12-03&zone=UTC")
    assert page == {"connected": False, "events": []}
    call(path + "?from=2026-01-01&to=2026-12-03&zone=UTC", status=422)
    event = dict(
        id=uuid.uuid4().hex,
        title="DBD-SYNTHETIC",
        description="",
        zone="UTC",
        dueDate="2026-12-18",
        endDate="2026-12-19",
    )
    call(path, event, status=503)
    assert not call(TASKS)


def check_openapi():
    schema = call("openapi/v1.json")
    paths = schema["paths"]
    for uri, verb, contract in [
        ("/api/planning/calendar", "post", "CalendarCreateRequestDto"),
        ("/api/planning/calendar/{id}", "put", "CalendarUpdateRequestDto"),
        ("/api/planning/google-tasks", "post", "GoogleTaskCreateRequestDto"),
        ("/api/planning/google-tasks/{id}", "put", "GoogleTaskUpdateRequestDto"),
        ("/api/automation/routines", "post", "RoutineCreateRequestDto"),
        ("/api/automation/routines/{id}", "put", "RoutineUpdateRequestDto"),
    ]:
        request = paths[uri][verb]["requestBody"]["content"]["application/json"]["schema"]
        assert request["$ref"] == "#/components/schemas/" + contract
    if os.environ.get("DAY_EXPORT_SCHEMA"):
        Path(os.environ["DAY_EXPORT_SCHEMA"]).write_text(
            json.dumps(schema, indent=2, sort_keys=True) + "\n"
        )


def change_mcp_key(scopes, expected=None, days=1, status=200):
    return call(
        "mcp-access",
        dict(
            passphrase=phrase,
            enabled=bool(scopes),
            expectedKeyId=expected,
            scopes=scopes,
            expiresInDays=days,
        ),
        status,
    )


def call_tool(credential, name, **arguments):
    result = rpc("tools/call", dict(name=name, arguments=arguments), credential)
    assert "result" in result and not result["result"].get("isError"), name
    return json.dumps(result["result"])


def check_connector_routes(token):
    connector(token, 200)
    connector("0" * 64, 401)
    connector("", 401, override={"Authorization": ""})
    connector(token, 403, method="GET")
    for path in [
        "/",
        "/api/session",
        "/api/session/unlock",
        "/api/mcp-access",
        "/api/openapi/v1.json",
        "/hub",
        "/api/mcp/",
        "/api/mcp?key=invalid",
        "/api/%6dcp",
        "/api/planning/tasks",
    ]:
        connector(token, 403, path=path)
    for bad in [
        {"Host": "localhost:7443"},
        {"Cookie": "session=fake"},
        {"CF-Connecting-IP": "invalid"},
        {"X-Forwarded-Proto": "http"},
        {"Origin": "https://evil.example"},
    ]:
        connector(token, 403, override=bad)
    call("session", status=403, extra={"CF-Connecting-IP": "192.0.2.10"})
    call("session", status=403, extra={"X-Forwarded-Proto": "https"})
    print("MCP-only listener, trusted hostname, forwarded transport and local route isolation OK")


def check_mcp_reads():
    assert not call("mcp-access")["enabled"]
    change_mcp_key(["invalid"], status=422)
    change_mcp_key(["today:read", "today:read"], status=422)
    change_mcp_key(["today:read"], days=-1, status=422)
    rpc("tools/list", {}, None, 401)
    token = change_mcp_key(["today:read"])
    profile = call("mcp-access")
    assert profile["enabled"] and profile["expiresUtc"] and profile["scopes"] == ["today:read"]
    assert token not in json.dumps(profile)
    assert profile["remoteEndpoint"] == "https://mcp.example.com/api/mcp"
    check_connector_routes(token)
    call("mcp-access", anon=True, bearer=token, status=401)
    change_mcp_key([], status=409)
    assert isinstance(token, str) and len(token) == 64
    init = rpc(
        "initialize",
        dict(
            protocolVersion="2025-11-25",
            capabilities={},
            clientInfo=dict(name="fixture", version="1"),
        ),
        token,
    )
    assert "result" in init
    assert [t["name"] for t in rpc("tools/list", {}, token)["result"]["tools"]] == ["today_get"]
    assert "overdue" in json.dumps(rpc("tools/call", dict(name="today_get", arguments={}), token))
    rpc(123, {}, token, 400)
    rpc("tools/call", False, token, 400)
    rpc("tools/call", dict(name="today_get", arguments={"confirmed": True}), token, 422)
    resources = rpc("resources/list", {}, token)["result"]["resources"]
    assert "overdue" in json.dumps(rpc("resources/read", dict(uri=resources[0]["uri"]), token))
    rpc("tools/call", dict(name="items_list", arguments={}), token, 403)
    rpc("tools/call", dict(name="item_create", arguments={}), token, 403)
    rpc("tools/call", dict(name="run_approve", arguments={}), token, 403)
    read_key = change_mcp_key(["planning:read", "automation:read"], profile["keyId"], 30)
    rpc("tools/list", {}, token, 401)
    connector(token, 401)
    change_mcp_key([], profile["keyId"], status=409)
    assert {t["name"] for t in rpc("tools/list", {}, read_key)["result"]["tools"]} == {
        "items_list",
        "item_history",
        "routines_list",
        "routine_preview",
        "runs_list",
    }
    assert not rpc("resources/list", {}, read_key)["result"]["resources"]
    rpc("resources/read", dict(uri=resources[0]["uri"]), read_key, 403)
    assert "DBD-SYNTHETIC" in call_tool(read_key, "items_list", limit=1)
    assert "DBD-SYNTHETIC" in call_tool(read_key, "item_history", id=call(TASKS)[0]["id"])
    assert "Plan my day" in call_tool(read_key, "routines_list")
    call_tool(read_key, "routine_preview", cron="0 8 * * *", zone="America/Vancouver")
    call_tool(read_key, "runs_list")
    assert change_mcp_key([], call("mcp-access")["keyId"]) == ""
    rpc("tools/list", {}, read_key, 401)
    print("MCP discovery, independent read scopes, rotation, stale changes and revocation OK")


def check_routines():
    routines = call("automation/routines")
    assert len(routines) == 3 and all(r["paused"] for r in routines)
    assert {r["name"] for r in routines} == {"Plan my day", "Review overdue tasks", "Weekly review"}
    assert len(call("automation/preview", dict(cron="0 8 * * *", zone="America/Vancouver"))) == 5
    call("automation/preview", dict(cron="invalid", zone="UTC"), 422)

    def run(kind, *, simulate):
        routine = next(x for x in routines if x["kind"] == kind)
        run_id = str(uuid.uuid4())
        url = f"automation/routines/{routine['id']}/run"
        request = dict(id=run_id, simulate=simulate)
        for _ in range(2):
            assert call(url, request, 202) == run_id
        for _ in range(30):
            found = [r for r in call("automation/runs") if r["id"] == run_id]
            assert len(found) == 1
            if found[0]["status"] not in ("queued", "waiting_for_unlock"):
                return found[0]
            time.sleep(0.4)
        raise RuntimeError(f"Routine {kind} did not leave the queue")

    simulation = run("plan", simulate=True)
    assert simulation["status"] == "completed" and simulation["summary"].startswith("Simulation")
    assert run("weekly", simulate=True)["status"] == "completed"
    assert len(call(TASKS)) == 1
    review = run("review", simulate=False)
    assert review["status"] == "waiting_for_approval"
    approve = "automation/runs/" + review["id"] + "/approve"
    call(approve, {})
    call(approve, {}, 409)
    assert call(TASKS)[0]["dueDate"] != "2020-01-01"
    tasks = call(TASKS)
    weekly = run("weekly", simulate=False)
    assert weekly["status"] == "completed" and "Due in the past 7 days" in weekly["summary"]
    assert call(TASKS) == tasks
    print("Simulation, review, approval, replay and weekly summary in run history OK")
    return next(r for r in routines if r["kind"] == "plan")


def check_mcp_writes():
    write_key = change_mcp_key(["planning:write", "automation:write"], days=0)
    assert call("mcp-access")["expiresUtc"] is None
    assert {t["name"] for t in rpc("tools/list", {}, write_key)["result"]["tools"]} == {
        "item_create",
        "item_update",
        "routine_create",
        "routine_update",
        "run_request",
    }
    rpc("tools/call", dict(name="items_list", arguments={}), write_key, 403)
    rpc("tools/call", dict(name="run_approve", arguments={}), write_key, 403)
    item = dict(id=str(uuid.uuid4()), title="DBD-SYNTHETIC MCP")
    assert item["id"] in call_tool(write_key, "item_create", item=item)
    item.update(version=1, priority=1)
    call_tool(write_key, "item_update", item=item)
    assert next(x for x in call(TASKS) if x["id"] == item["id"])["priority"] == 1
    draft = dict(
        id=str(uuid.uuid4()),
        name="Synthetic",
        kind="weekly",
        cron="0 8 * * *",
        zone="America/Vancouver",
        version=0,
        nextUtc=[],
        paused=True,
    )
    call_tool(write_key, "routine_create", routine=draft)
    draft.update(name="Revised", version=1)
    call_tool(write_key, "routine_update", routine=draft)
    assert any(x["name"] == "Revised" for x in call("automation/routines"))
    run_id = str(uuid.uuid4())
    assert run_id in call_tool(
        write_key, "run_request", routineId=draft["id"], id=run_id, simulate=True
    )
    for _ in range(30):
        if any(x["id"] == run_id and x["status"] == "completed" for x in call("automation/runs")):
            break
        time.sleep(0.4)
    else:
        raise RuntimeError("MCP simulation did not complete")
    call("session/lock", {})
    rpc("tools/list", {}, write_key, 401)
    call("session/unlock", dict(passphrase=phrase))
    session()
    assert change_mcp_key([], call("mcp-access")["keyId"]) == ""
    print("MCP scoped commands share REST behaviour, approval isolation and vault lock OK")


def check_session_change():
    call("session/change", dict(passphrase=phrase, newPassphrase=phrase + " abc", idleMinutes=3))
    assert not session()["unlocked"]
    call("session/unlock", dict(passphrase=phrase + " abc"))
    assert session()["idleMinutes"] == 3
    call("session/change", dict(passphrase=phrase + " abc", newPassphrase=phrase, idleMinutes=5))
    session()
    call("session/unlock", dict(passphrase=phrase))
    session()


def check_locked_scheduler(routine):
    # Leave time to lock before the next minute on slower machines.
    remaining = 60 - time.time() % 60
    if remaining < 5:
        time.sleep(remaining + 0.1)
    routine.update(paused=False, cron="* * * * *")
    url = "automation/routines/" + routine["id"]
    call(url, routine, method="PUT")
    call(url, routine, status=409, method="PUT")
    call("session/lock", {})
    call(TASKS, status=401)
    # Real scheduler tick while no browser or principal is authorized.
    for _ in range(72):
        pending = subprocess.check_output(
            [
                "psql",
                "-XAtqw",
                "-c",
                "select count(*) from automation.runs where status='waiting_for_unlock'",
            ]
        ).strip()
        if pending == b"1":
            break
        time.sleep(1)
    else:
        raise RuntimeError("missed locked tick")
    call("session/unlock", dict(passphrase=phrase))
    session()
    for _ in range(15):
        rows = call("automation/runs")
        if rows[0]["status"] == "completed":
            break
        time.sleep(0.5)
    assert rows[0]["status"] == "completed"
    routine = next(r for r in call("automation/routines") if r["kind"] == "plan")
    routine.update(paused=True)
    call(url, routine, method="PUT")
    call("session/lock", {})
    print("Locked scheduler tick and resume OK")


def check_restart():
    assert call("session/unlock", dict(passphrase=phrase)) is True
    assert session()["unlocked"]
    call(TASKS, status=401, anon=True)
    assert call(TASKS)[0]["priority"] == 2
    assert call("planning/today")["overdue"] == 1
    check_openapi()
    check_mcp_reads()
    plan = check_routines()
    check_mcp_writes()
    check_session_change()
    check_locked_scheduler(plan)


if __name__ == "__main__":
    scenarios = {
        "debug": debug_tasks,
        "first": check_first_unlock,
        "restart": check_restart,
        "rotation": prepare_rotation,
        "recovered": check_recovered_session,
    }
    scenario = scenarios[sys.argv[1]]
    if not debug_mode:
        check_locked_session()
    scenario()
