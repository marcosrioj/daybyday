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
from urllib.parse import parse_qs, urlencode, urlsplit

from backup_checks import check_backups, sql
from memory_checks import check_memory
from oauth_client import connect
from question_checks import check_questions
from sms_checks import check_sms

root = Path(sys.argv[1])
if (
    not re.fullmatch(r"/tmp/day-test[.][a-zA-Z0-9]{8}", str(root))
    or not (root / "data/postmaster.pid").is_file()
):
    raise SystemExit("Expected the isolated test harness.")
tls = ssl.create_default_context(cafile=str(root / "app/ca.crt"))
token = None
address = None
cookies = {}


def request(
    path,
    status=200,
    data=None,
    *,
    method=None,
    download=False,
    log_warning=False,
    machine=False,
    form=False,
    **extra,
):
    payload = data if data is None or isinstance(data, bytes) else json.dumps(data)
    if form:
        payload = urlencode(data)
    headers = {
        "Host": "localhost:7443",
        "Origin": "https://localhost:7443",
        "Accept": "application/octet-stream" if download else "application/json, text/event-stream",
        "Content-Type": "application/octet-stream"
        if isinstance(data, bytes)
        else "application/x-www-form-urlencoded"
        if form
        else "application/json",
        **extra,
    }
    if machine or "Authorization" in headers:
        # A client has no browser session, so it sends neither an origin nor a cookie.
        del headers["Origin"]
    elif cookies:
        headers["Cookie"] = "; ".join(f"{name}={value}" for name, value in cookies.items())
    client = http.client.HTTPSConnection("localhost", 17443, context=tls, timeout=600)
    try:
        client.request(
            method or ("POST" if data is not None else "GET"),
            path if path.startswith("/") else "/api/" + path,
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
        assert not token or token.encode() not in raw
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
    return request(address, status, rpc, Authorization="Bearer " + token).get("result", {})


def assistant(*scopes, central_memory=False):
    """Connect an assistant to the signed-in user's own MCP address and use its token from here on."""
    global token
    token = None
    issued = connect(
        lambda path, body=None, status=200: request(
            path, status, body, **(local if body is not None else {})
        ),
        lambda path, body, form=False: request(path, 200, body, machine=True, form=form),
        "https://localhost:7443" + address,
        scopes,
        central_memory,
    )[1]
    token = issued["access_token"]


def disconnect():
    """Remove every assistant. A token stops working at once."""
    for connection in request("oauth/connections")["items"]:
        assert request("oauth/connections/" + connection["id"], method="DELETE", **local)
    assert request("oauth/connections")["items"] == []
    invoke("tasks_list", status=401)


for attempt in range(80):
    try:
        session = request("session")
        break
    except OSError:
        if attempt == 79:
            raise
        time.sleep(0.25)

assert not session["authenticated"] and not session["email"] and not session["role"]
assert session["providers"] == [{"id": "google", "name": "Google"}]
request("questions", 401)
request("mail/notifications", 401)
request("openapi/v1.json", 401)
request("integrations/google/connect", 401, {})
csrf_header = {"X-CSRF": session["csrf"]}
request("session/login", 404, {"provider": "unknown", "returnTo": "/#/today"}, **csrf_header)
url = request("session/login", 200, {"provider": "google", "returnTo": "/#/today"}, **csrf_header)
state = parse_qs(urlsplit(url).query)["state"][0]
assert request(f"session/google/callback?state={state}&code={state}", 302) == "/#/today"
session = request("session")
assert session["authenticated"] and session["email"] == "daybyday.test.fixture@gmail.com"
assert session["role"] == "user"
csrf = session["csrf"]
local = {"X-CSRF": csrf}
# A new account has its key from the start. What it writes below is encrypted in the database.
assert request("encryption") == {
    "encrypted": True,
    "changedUtc": None,
    "nextChangeUtc": None,
    "available": True,
}
# Signing in connects nothing. The Integrations page starts a separate consent for mail, tasks and calendar.
(google,) = request("integrations")
assert google["provider"] == "google" and google["configured"] and not google["connected"]
assert [item["id"] for item in google["capabilities"] if not item["granted"]] == [
    "tasks",
    "calendar",
    "mail",
    "mail_manage",
]
url = request("integrations/google/connect", 200, {}, **local)
assert all(
    name in parse_qs(urlsplit(url).query)["scope"][0]
    for name in ("gmail.readonly", "gmail.modify", "gmail.send", "tasks", "calendar.events")
)
request("integrations/unknown/connect", 404, {}, **local)
# Everyone starts as an ordinary user. The first admin is chosen in the database, and it applies at once.
for path in ("admin/overview", "admin/variables", "users"):
    request(path, 403)
sql("UPDATE security.users SET role = 'admin' WHERE email = :'email'", email=session["email"])
assert request("session")["role"] == "admin"
assert request("admin/overview")["users"] == 1
(person,) = request("users")["items"]
request(f"users/{person['id']}/role", 409, {"role": "user"}, method="PUT", **local)
for route in (
    "planning/calendar?from=2026-01-01&to=2026-01-02&zone=UTC",
    "planning/tasks",
    "planning/tasks/occurrences?from=2026-01-01&to=2026-01-02",
    "activity",
    "openapi/v1.json",
):
    request(route)
request("planning/calendar/sample", 404)
request("planning/tasks/sample?listId=personal", 404)
request("planning/tasks/sample", 400)
request("planning/calendar/sample", 400, method="DELETE", **local)
request("planning/tasks/sample?listId=personal", 400, method="DELETE", **local)
request("planning/tasks/sample", 400, method="DELETE", **local, **{"If-Match": '"task"'})
request("activity", 422, **{"DayByDay-Target": ""})
request("activity", 422, **{"DayByDay-Target": "x" * 2049})
for target, incomplete in (
    ("calendar", {"etag": '"event"'}),
    ("tasks", {"etag": '"task"', "listId": "list", "completed": True}),
    ("tasks", {"etag": '"task"', "listId": "list", "dueDate": None}),
):
    completion = f"planning/{target}/sample/completion"
    request(completion, 403, incomplete, method="PUT")
    request(completion, 400, incomplete, method="PUT", **local)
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
# This disposable host has no OpenAI key. The status says so and nothing else.
missing = {"ready": False, "problem": "openai_key_required", "model": None, "effort": None}
assert openai == {"mail": missing, "sms": missing}
email = {"to": ["someone@example.com"], "subject": "Sample", "body": "Synthetic message."}
request("mail/messages", 403, email)
request("mail/messages", 422, email, **local)
request("mail/messages", 422, {**email, "to": []}, **local)
# Attachments lift the host's 64 KiB body limit for this route only. Mail is still disconnected.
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
# Pub/Sub reaches the push route only through the connector listener.
request("mail/push", 401, {"message": {}}, Authorization="Bearer synthetic.token")
request("session", 403, Origin="https://other.example.com")
request("session", 403, Host="other.example.com")
request("integrations/google/connect", 403, {})
# Each user has one MCP address, which their own approved assistants can use and nobody else.
access = request("mcp-access")
assert access["oAuthEnabled"]
address = access["address"].removeprefix("https://localhost:7443")
assert str(uuid.UUID(address[1:])) == address[1:] == person["id"]
other = "/" + str(uuid.uuid4())
rpc = {"jsonrpc": "2.0", "id": 1, "method": "tools/list", "params": {}}
for path in (address, "/api/mcp"):
    request(path, 401, rpc, machine=True)
metadata = request("/.well-known/oauth-protected-resource" + address, machine=True)
assert metadata["resource"] == access["address"]
assistant("planning:read", "activity:read", "activity:write", "knowledge:read", "knowledge:write")
bearer = {"Authorization": "Bearer " + token}
request(address, 200, rpc, **bearer)
request(other, 401, rpc, **bearer)
request("/api/mcp", 401, rpc, **bearer)
invoke("task_delete", status=403)
invoke("event_delete", status=403)
invoke("task_completion", status=403)
invoke("event_completion", status=403)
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
# A token opens nothing but the MCP address.
for path in ("planning/calendar/sample", "activity", "questions", "backups", "session"):
    request(path, 401, **bearer)
request("activity", 403, {"interactionId": interaction, "detail": "No CSRF."})
request("activity", 200, {"interactionId": interaction, "detail": "Validated from web."}, **local)
page = request(endpoint)
items = page["items"]
assert {(item["source"], item["agent"]) for item in items} == {
    ("mcp", "Synthetic assistant"),
    ("web", None),
}
assert page["total"] == len(items) and not page["hasMore"]
check_questions(request, invoke, local)
check_backups(request, local, bearer, endpoint, root)
disconnect()
assistant(
    "planning:read", "planning:write", "knowledge:read", "knowledge:write", central_memory=True
)
check_memory(request, address, token, invoke, local)
disconnect()
# Attempts with no mail account and unknown records give the disposable host real targets.
assistant("planning:write", "mail:send")
record = uuid.uuid4().hex
reminder = uuid.uuid4().hex
email = {**email, "listId": "personal", "taskId": reminder}
sent = invoke("mail_send", {"email": email, "detail": "Send the disposable reminder."})
assert sent["isError"]
unlinked = {name: value for name, value in email.items() if name not in ("listId", "taskId")}
files = {**unlinked, "attachments": [{"fileName": "sample.bin", "base64": sample_file}]}
large = invoke("mail_send", {"email": files, "detail": "Send the disposable file."})
assert large["isError"] and "No mailbox is connected" in json.dumps(large)
completion = {"etag": '"sample"', "completed": True}
detail = "Check the disconnected account."
for task_id in (record, uuid.uuid4().hex):
    result = invoke(
        "task_completion",
        {
            "id": task_id,
            "completion": {**completion, "listId": "personal", "dueDate": None},
            "detail": detail,
        },
    )
    assert result["isError"]
event = invoke("event_completion", {"id": record, "completion": completion, "detail": detail})
assert event["isError"]
disconnect()
scope = {"DayByDay-Target": f"list=personal task={record}"}
(task,) = request("activity", **scope)["items"]
assert task["target"] == scope["DayByDay-Target"] and task["action"] == "task_completion"
# A task can change lists, so its ID finds its activity. The list in the target does not decide.
moved = {"DayByDay-Target": f"list=personal2 task={record}"}
assert request("activity", **moved)["items"] == [task]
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
assert not request("activity?source=mail")["items"]
request("activity?source=api", 422)
check_sms(request, local, person["id"], assistant, invoke, disconnect)
assert request("session/logout", 200, {}, **local)
request("activity", 401)
assert not request("session")["authenticated"]
print(
    "Sign-in, CSRF, first admin, OAuth, scoped MCP, revocation, activity, simulated text messages and "
    "logout passed."
)
