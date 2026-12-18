"""Exercise a disposable host with no configured Google account."""

import http.client
import json
import re
import ssl
import sys
import time
import uuid
from pathlib import Path

from question_checks import check_questions

root = Path(sys.argv[1])
if (
    not re.fullmatch(r"/tmp/day-test[.][a-zA-Z0-9]{8}", str(root))
    or not (root / "data/postmaster.pid").is_file()
):
    raise SystemExit("Expected the isolated test harness.")
tls = ssl.create_default_context(cafile=str(root / "app/ca.crt"))
key = None


def request(path, status=200, data=None, *, method=None, **extra):
    headers = {
        "Host": "localhost:7443",
        "Origin": "https://localhost:7443",
        "Accept": "application/json, text/event-stream",
        "Content-Type": "application/json",
        **extra,
    }
    if "Authorization" in headers:
        del headers["Origin"]
    client = http.client.HTTPSConnection("localhost", 17443, context=tls, timeout=600)
    try:
        client.request(
            method or ("POST" if data is not None else "GET"),
            "/api/" + path,
            None if data is None else json.dumps(data),
            headers,
        )
        response = client.getresponse()
        body = response.read().decode()
        assert response.status == status, (path, response.status, status)
        assert not key or key not in body
        if response.getheader("Content-Type", "").startswith("text/event-stream"):
            body = next(line[5:] for line in body.splitlines() if line.startswith("data:"))
        return json.loads(body) if body and status in (200, 201) else {}
    finally:
        client.close()


def invoke(name, arguments=None, status=200):
    rpc = {
        "jsonrpc": "2.0",
        "id": 1,
        "method": "tools/call",
        "params": {"name": name, "arguments": arguments or {}},
    }
    return request("mcp", status, rpc, Authorization="Bearer " + key).get("result", {})


for attempt in range(80):
    try:
        session = request("session")
        break
    except OSError:
        if attempt == 79:
            raise
        time.sleep(0.25)

assert not session["connected"] and not session["configured"]
previous = root / "interaction"
if sys.argv[2:] == ["--upgraded"]:
    preserved = request("activity?interactionId=" + previous.read_text())
    assert len(preserved) == 4
    assert request("questions") == {"items": [], "hasMore": False}
    print("Existing activity survived the two-schema upgrade.")
csrf = session["csrf"]
local = {"Cookie": "__Host-Anti=" + csrf, "X-CSRF": csrf}
for route in (
    "planning/calendar?from=2026-01-01&to=2026-01-02&zone=UTC",
    "planning/google-tasks",
    "activity",
    "automation/routines",
    "openapi/v1.json",
):
    request(route)
request("session", 403, Origin="https://other.example.com")
request("session", 403, Host="other.example.com")
request("session/google", 403, {})
request("mcp", 401, {})
assert not request("mcp-access")["enabled"]
access = {
    "scopes": [
        "planning:read",
        "activity:read",
        "activity:write",
        "automation:read",
        "automation:write",
        "knowledge:read",
        "knowledge:write",
    ],
    "expectedKeyId": None,
}
request("mcp-access", 403, access)
key = request("mcp-access", 200, access, **local)
assert re.fullmatch("[a-f0-9]{64}", key)
access_id = request("mcp-access")["keyId"]
request("mcp-access", 409, access, **local)
invoke("task_delete", status=403)
invoke("event_delete", status=403)
invoke("routine_create", status=422)
result = invoke("tasks_list", {"detail": "Read the disposable task list."})
interaction = str(uuid.UUID(result["_meta"]["interactionId"]))
assert not result.get("isError")
result = invoke(
    "activity_append",
    {"interactionId": interaction, "detail": "Confirmed the account is disconnected."},
)
assert not result.get("isError")
history = invoke("activity_list", {"interactionId": interaction})
assert "Confirmed the account is disconnected." in json.dumps(history)
routines = invoke("routines_list")
assert "Plan my day" in json.dumps(routines)
endpoint = "activity?interactionId=" + interaction
bearer = {"Authorization": "Bearer " + key}
request("activity", 403, {"interactionId": interaction, "detail": "No CSRF."})
request("activity", 200, {"interactionId": interaction, "detail": "Validated from API."}, **bearer)
request("activity", 200, {"interactionId": interaction, "detail": "Validated from web."}, **local)
items = request(endpoint, **bearer)
assert {item["source"] for item in items} == {"mcp", "api", "web"}
assert items == request(endpoint)
previous.write_text(interaction)
check_questions(request, invoke, local, bearer)
assert request("mcp-access?expectedKeyId=" + access_id, method="DELETE", **local)
request("mcp", 401, {}, **bearer)
request("activity", 401, **bearer)
assert not request("mcp-access")["enabled"]
print("Direct local access, CSRF, scoped MCP, key revocation and persistent activity passed.")
