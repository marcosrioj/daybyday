"""Exercise a disposable host with synthetic Google HTTP responses."""

import base64
import http.client
import json
import re
import ssl
import sys
import time
import uuid
from http.cookies import SimpleCookie
from pathlib import Path
from urllib.parse import parse_qs, urlsplit

from backup_checks import check_backups
from question_checks import check_questions

root = Path(sys.argv[1])
if (
    not re.fullmatch(r"/tmp/day-test[.][a-zA-Z0-9]{8}", str(root))
    or not (root / "data/postmaster.pid").is_file()
):
    raise SystemExit("Expected the isolated test harness.")
tls = ssl.create_default_context(cafile=str(root / "app/ca.crt"))
key = None
cookies = {}


def request(
    path, status=200, data=None, *, method=None, download=False, log_warning=False, **extra
):
    payload = data if data is None or isinstance(data, bytes) else json.dumps(data)
    headers = {
        "Host": "localhost:7443",
        "Origin": "https://localhost:7443",
        "Accept": "application/octet-stream" if download else "application/json, text/event-stream",
        "Content-Type": "application/octet-stream"
        if isinstance(data, bytes)
        else "application/json",
        **extra,
    }
    if "Authorization" in headers:
        del headers["Origin"]
    elif cookies:
        headers["Cookie"] = "; ".join(f"{name}={value}" for name, value in cookies.items())
    client = http.client.HTTPSConnection("localhost", 17443, context=tls, timeout=600)
    try:
        client.request(
            method or ("POST" if data is not None else "GET"),
            "/api/" + path,
            payload,
            headers,
        )
        response = client.getresponse()
        raw = response.read()
        assert response.status == status, (path.split("?")[0], response.status, status)
        for name, value in response.getheaders():
            if name.lower() == "set-cookie":
                for k, morsel in SimpleCookie(value).items():
                    if morsel.value:
                        cookies[k] = morsel.value
                    else:
                        cookies.pop(k, None)
        if status == 302:
            return response.getheader("Location")
        assert not key or key.encode() not in raw
        assert response.getheader("DayByDay-Activity") == ("unconfirmed" if log_warning else None)
        if download:
            assert response.getheader("Cache-Control") == "no-store"
            assert response.getheader("Content-Type") == "application/octet-stream"
            disposition = response.getheader("Content-Disposition", "")
            assert disposition.startswith("attachment;") and ".daybyday.json" in disposition
            return raw
        body = raw.decode()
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

assert not session["connected"] and not session["authenticated"] and not session["email"]
request("questions", 401)
request("mail/notifications", 401)
request("openapi/v1.json", 401)
request("session/google", 401, {})
csrf_header = {"X-CSRF": session["csrf"]}
if session["configured"]:
    url = request("session/login", 200, {"returnTo": "/#/today"}, **csrf_header)
else:
    url = request(
        "session/setup",
        200,
        {"clientId": "fixture-2026.apps.googleusercontent.com", "clientSecret": "fixture-secret"},
        **csrf_header,
    )
state = parse_qs(urlsplit(url).query)["state"][0]
assert request(f"session/google/callback?state={state}&code={state}", 302) == "/#/today"
session = request("session")
assert session["authenticated"] and session["configured"]
if session["connected"]:
    assert request("session/google", method="DELETE", **{"X-CSRF": session["csrf"]})
    session = request("session")
assert not session["connected"]
assert not session["occurrencesConfigured"] and not session["occurrencesConnected"]
assert not session["mailConnected"]
previous = root / "interaction"
if sys.argv[2:] == ["--upgraded"]:
    preserved = request("activity?interactionId=" + previous.read_text())
    assert preserved["total"] == 4 and len(preserved["items"]) == 4
    assert request("questions") == {"items": [], "hasMore": False, "total": 0}
    print("Existing activity survived the upgrade.")
csrf = session["csrf"]
local = {"X-CSRF": csrf}
for route in (
    "planning/calendar?from=2026-01-01&to=2026-01-02&zone=UTC",
    "planning/google-tasks",
    "planning/google-tasks/occurrences?from=2026-01-01&to=2026-01-02",
    "activity",
    "openapi/v1.json",
):
    request(route)
request("planning/calendar/sample", 404)
request("planning/google-tasks/sample?listId=personal", 404)
request("planning/google-tasks/sample", 400)
request("planning/calendar/sample", 400, method="DELETE", **local)
request("planning/google-tasks/sample?listId=personal", 400, method="DELETE", **local)
request("planning/google-tasks/sample", 400, method="DELETE", **local, **{"If-Match": '"task"'})
request("activity", 422, **{"DayByDay-Target": ""})
request("activity", 422, **{"DayByDay-Target": "x" * 2049})
for path in ("automation/routines", "automation/runs"):
    request(path, 404)
for target, incomplete in (
    ("calendar", {"etag": '"event"'}),
    ("google-tasks", {"etag": '"task"', "listId": "list", "completed": True}),
    ("google-tasks", {"etag": '"task"', "listId": "list", "dueDate": None}),
):
    completion = f"planning/{target}/sample/completion"
    request(completion, 403, incomplete, method="PUT")
    request(completion, 400, incomplete, method="PUT", **local)
complete_day = "planning/google-tasks/sample/complete-day"
day = {"etag": '"task"', "listId": "list", "dueDate": "2026-12-18", "nextDate": "2026-12-19"}
request(complete_day, 403, day)
request(complete_day, 400, {k: v for k, v in day.items() if k != "nextDate"}, **local)
request(complete_day, 404, day, **local)
mail = request("mail")
assert not mail["connected"] and not mail["watching"] and not mail["triageEnabled"]
assert request("mail/notifications") == []
mark_read = "mail/notifications/read"
selection = {"ids": [str(uuid.uuid4())]}
request(mark_read, 403, selection, method="PUT")
request(mark_read, 422, {"ids": []}, method="PUT", **local)
assert request(mark_read, 200, selection, method="PUT", **local)
assert request("mail/notifications") == []
openai = request("openai")
assert openai["provider"] == "chatgpt" and not openai["ready"]
assert openai["problem"] == "chatgpt_disconnected" and openai["chatGpt"]["signIn"] == "idle"
assert not openai["platform"]["connected"] and openai["platform"]["keyHint"] is None
email = {"to": ["someone@example.com"], "subject": "Sample", "body": "Synthetic message."}
request("mail/messages", 403, email)
request("mail/messages", 422, email, **local)
request("mail/messages", 422, {**email, "to": []}, **local)
# Attachments lift the host's 64 KiB body limit for this route only. Gmail is still disconnected.
sample_file = base64.b64encode(bytes(100_000)).decode()
attached = {**email, "attachments": [{"fileName": "sample.bin", "base64": sample_file}]}
request("mail/messages", 422, attached, **local)
request(
    "mail/messages",
    422,
    {**email, "attachments": [{"fileName": "setup.exe", "text": "a"}]},
    **local,
)
request("mail/watch", 403, {})
request("openai/chatgpt", 403, method="DELETE")
request("openai/platform/key", 403, {"key": "sk-" + "0" * 32}, method="PUT")
request("openai/platform/key", 422, {"key": "not-a-key"}, method="PUT", **local)
request(
    "openai/settings",
    422,
    {"provider": "other", "model": "m", "effort": None},
    method="PUT",
    **local,
)
request("openai/models?provider=platform", 422)
# Pub/Sub reaches the push route only through the connector listener.
request("mail/push", 401, {"message": {}}, Authorization="Bearer synthetic.token")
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
invoke("task_completion", status=403)
invoke("event_completion", status=403)
for retired in ("routines_list", "runs_list", "routine_create", "run_request"):
    invoke(retired, status=403)
occurrences = invoke("task_occurrences", {"from": "2026-01-01", "to": "2026-01-02"})
assert not occurrences.get("isError")
result = invoke("tasks_list", {"detail": "Read the disposable task list."})
interaction = str(uuid.UUID(result["_meta"]["interactionId"]))
assert not result.get("isError")
result = invoke(
    "activity_append",
    {"interactionId": interaction, "detail": "Confirmed the account is disconnected."},
)
assert not result.get("isError"), result
history = invoke("activity_list", {"interactionId": interaction})
assert "Confirmed the account is disconnected." in json.dumps(history)
endpoint = "activity?interactionId=" + interaction
bearer = {"Authorization": "Bearer " + key}
request("planning/calendar/sample", 401, **bearer)
request("planning/google-tasks/sample?listId=personal", 401, **bearer)
request("activity", 403, {"interactionId": interaction, "detail": "No CSRF."})
request("activity", 200, {"interactionId": interaction, "detail": "Validated from API."}, **bearer)
request("activity", 200, {"interactionId": interaction, "detail": "Validated from web."}, **local)
page = request(endpoint, **bearer)
items = page["items"]
assert {item["source"] for item in items} == {"mcp", "api", "web"}
assert page["total"] == len(items) and not page["hasMore"]
assert page == request(endpoint)
previous.write_text(interaction)
check_questions(request, invoke, local, bearer)
check_backups(request, local, bearer, endpoint, root)
assert request("mcp-access?expectedKeyId=" + access_id, method="DELETE", **local)
request("mcp", 401, {}, **bearer)
request("activity", 401, **bearer)
assert not request("mcp-access")["enabled"]
# Disconnected provider attempts give the disposable host real task and event targets.
key = request(
    "mcp-access", 200, {"scopes": ["planning:write", "mail:send"], "expectedKeyId": None}, **local
)
access_id = request("mcp-access")["keyId"]
record = uuid.uuid4().hex
reminder = uuid.uuid4().hex
email = {**email, "listId": "personal", "taskId": reminder}
sent = invoke("mail_send", {"email": email, "detail": "Send the disposable reminder."})
assert sent["isError"]
unlinked = {key: value for key, value in email.items() if key not in ("listId", "taskId")}
files = {**unlinked, "attachments": [{"fileName": "sample.bin", "base64": sample_file}]}
large = invoke("mail_send", {"email": files, "detail": "Send the disposable file."})
assert large["isError"] and "Gmail is not connected" in json.dumps(large)
completion = {"etag": '"sample"', "completed": True}
detail = "Check the disconnected account."
for list_id in ("personal", "personal2"):
    result = invoke(
        "task_completion",
        {
            "id": record,
            "completion": {**completion, "listId": list_id, "dueDate": None},
            "detail": detail,
        },
    )
    assert result["isError"]
event = invoke("event_completion", {"id": record, "completion": completion, "detail": detail})
assert event["isError"]
assert request("mcp-access?expectedKeyId=" + access_id, method="DELETE", **local)
scope = {"DayByDay-Target": f"list=personal task={record}"}
(task,) = request("activity", **scope)["items"]
assert task["target"] == scope["DayByDay-Target"] and task["action"] == "task_completion"
note_id = request("activity", 200, {"interactionId": task["id"], "detail": detail}, **local)
(note,) = request("activity?limit=1", **scope)["items"]
assert note["id"] == note_id and note["interactionId"] == task["id"]
assert request("activity?source=web", **scope)["items"] == [note]
page = request("activity?limit=1", **scope)
assert page["total"] == 2 and page["hasMore"]
assert request("activity?limit=1&offset=1", **scope) == {
    "items": [task],
    "hasMore": False,
    "total": 2,
}
# The server matches text without regard to case and treats wildcards literally.
found = request("activity", **scope, **{"DayByDay-Search": "DISCONNECTED ACCOUNT"})
assert found["total"] == 2 and {row["id"] for row in found["items"]} == {note["id"], task["id"]}
assert request("activity", **scope, **{"DayByDay-Search": note["id"][:13].upper()})["items"] == [
    note
]
assert not request("activity", **scope, **{"DayByDay-Search": "%"})["items"]
assert request("activity", **scope, **{"DayByDay-Search": "no such text"}) == {
    "items": [],
    "hasMore": False,
    "total": 0,
}
request("activity", 422, **{"DayByDay-Search": "x" * 101})
assert not request("activity?offset=2", **scope)["items"]
assert not request("activity?changesOnly=true", **scope)["items"]
assert not request("activity?interactionId=" + event["_meta"]["interactionId"], **scope)["items"]
(event_row,) = request("activity", **{"DayByDay-Target": f"primary event={record}"})["items"]
assert event_row["id"] == event["_meta"]["interactionId"]
(mail_row,) = request("activity", **{"DayByDay-Target": f"list=personal task={reminder}"})["items"]
assert mail_row["action"] == "mail_send" and mail_row["source"] == "mcp"
assert mail_row["id"] == sent["_meta"]["interactionId"]
assert not request("activity?source=gmail")["items"]
assert request("session/logout", 200, {}, **local)
request("activity", 401)
assert request("session")["configured"]
print("Synthetic owner login, CSRF, scoped MCP, revocation, activity and logout passed.")
