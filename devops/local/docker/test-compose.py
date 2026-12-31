"""Exercise the built images using one temporary Compose project and synthetic credentials."""

import argparse
import base64
import hashlib
import hmac
import http.client
import io
import json
import os
import ssl
import sys
import tarfile
import tempfile
import time
import uuid
from http.cookies import SimpleCookie
from pathlib import Path
from urllib.parse import parse_qs, urlencode, urlsplit

import cli

sys.path.insert(0, str(cli.REPO / "tests"))
from oauth_client import connect  # noqa: E402

PORT = 17443
AUTHORITY = "localhost:7443"
MCP_PORT = 18081
MCP_HOST = "mcp.example.com"
WEB_HOST = "web.example.com"
EMAIL = "daybyday.fixture@gmail.com"
# The access to Twilio of this check. Nothing here can reach Twilio, and no such account exists.
TWILIO = dict(
    zip(
        cli.TWILIO_KEYS,
        ("AC" + "0" * 32, "SK" + "0" * 32, "synthetic-api-secret", "synthetic-signing-secret"),
        strict=True,
    )
)
# An address in the right shape that belongs to nobody in this installation.
OTHER_ADDRESS = "/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22"
# Every tool that the planning, activity and memory scopes open.
TOOLS = 43
SCOPES = tuple(
    f"{name}:{mode}" for name in ("planning", "activity", "memory") for mode in ("read", "write")
)


class Client:
    def __init__(self, home, host=AUTHORITY):
        self.tls = ssl.create_default_context(cafile=str(home / "app/ca.crt"))
        self.host = host
        self.cookies = {}
        self.token = None
        # The signed-in user's own MCP address: a slash and their ID.
        self.address = None

    def browser(self, path, body=None, *, method=None, status=200):
        headers = {"Host": self.host}
        if method or body is not None:
            headers["Origin"] = "https://" + self.host
            headers["X-CSRF"] = self.cookies["__Host-Anti"]
        return self.request(
            path,
            body,
            method=method,
            status=status,
            headers=headers,
            connector=self.host != AUTHORITY,
            cookies=self.cookies,
        )

    def sign_in(self):
        state = self.browser("/api/session")
        cli.check(
            state["authenticated"] is False
            and state["providers"] == [{"id": "google", "name": "Google"}]
            and not state["email"]
            and state["csrf"] == self.cookies["__Host-Anti"],
            "Unexpected anonymous session.",
        )
        self.browser("/api/questions", status=401)
        self.browser("/api/backups", status=401)
        self.browser("/api/openapi/v1.json", status=401)
        self.browser("/api/mcp-access", status=401)
        destination = "/#/questions"
        url = self.browser("/api/session/login", {"provider": "google", "returnTo": destination})
        query = parse_qs(urlsplit(url).query)
        cli.check(
            query["redirect_uri"] == [f"https://{self.host}/api/session/google/callback"]
            and query["code_challenge_method"] == ["S256"]
            and query["scope"] == ["openid email"],
            "Unexpected Google redirect, scope or PKCE method.",
        )
        code = "~".join((query["nonce"][0], query["code_challenge"][0], self.host))
        callback = "/api/session/google/callback?" + urlencode(
            {"state": query["state"][0], "code": code}
        )
        cli.check(self.browser(callback, status=302) == destination, "Synthetic sign-in failed.")
        cli.check(self.browser("/api/session")["email"] == EMAIL, "Missing browser session.")
        cli.check(
            [(item["provider"], item["connected"]) for item in self.browser("/api/integrations")]
            == [("google", False)],
            "Signing in connected an integration.",
        )
        self.address = urlsplit(self.browser("/api/mcp-access")["address"]).path

    def assistant(self, scopes):
        """Connect an assistant through the public MCP hostname and use its token from here on."""
        self.token = connect(
            lambda path, body=None, status=200: self.browser(path, body, status=status),
            lambda path, body, form=False: self.request(path, body, form=form, connector=True),
            f"https://{MCP_HOST}{self.address}",
            scopes,
        )[1]["access_token"]

    def disconnect(self):
        for connection in self.browser("/api/oauth/connections")["items"]:
            self.browser("/api/oauth/connections/" + connection["id"], method="DELETE")

    def request(
        self,
        path,
        body=None,
        *,
        method=None,
        status=200,
        headers=None,
        bearer=False,
        connector=False,
        form=False,
        cookies=None,
    ):
        # The test connector is a second local loopback socket. No external DNS or Cloudflare calls.
        if connector:
            connection = http.client.HTTPConnection("127.0.0.1", MCP_PORT, timeout=10)
            request_headers = {
                "Host": MCP_HOST,
                "X-Forwarded-Proto": "https",
                "CF-Connecting-IP": "192.0.2.17",
            }
        else:
            connection = http.client.HTTPSConnection(
                "127.0.0.1", PORT, timeout=10, context=self.tls
            )
            request_headers = {"Host": AUTHORITY}
        try:
            if cookies:
                request_headers["Cookie"] = "; ".join(f"{k}={v}" for k, v in cookies.items())
            if body is not None:
                request_headers["Content-Type"] = (
                    "application/x-www-form-urlencoded" if form else "application/json"
                )
            if bearer and self.token:
                request_headers["Authorization"] = "Bearer " + self.token
            payload = None
            if body is not None:
                payload = (urlencode(body) if form else json.dumps(body)).encode()
            connection.request(
                method or ("GET" if body is None else "POST"),
                path,
                payload,
                {**request_headers, **(headers or {})},
            )
            response = connection.getresponse()
            payload = response.read().decode()
            cli.check(
                response.status in (status if isinstance(status, tuple) else (status,)),
                f"{path.split('?')[0]} returned {response.status}, expected {status}.",
            )
            if cookies is not None:
                for name, value in response.getheaders():
                    if name.lower() == "set-cookie":
                        for key, cookie in SimpleCookie(value).items():
                            if cookie.value:
                                cookies[key] = cookie.value
                            else:
                                cookies.pop(key, None)
            if status in (301, 302):
                return response.getheader("Location")
            if response.getheader("Content-Type", "").startswith(("text/html", "text/xml")):
                return payload
            if path in (self.address, OTHER_ADDRESS) and response.status == 401:
                # An address points to its own metadata, which is how a client finds the sign-in page.
                metadata = (
                    "resource_metadata="
                    f'"https://{MCP_HOST}/.well-known/oauth-protected-resource{path}"'
                )
                cli.check(
                    response.getheader("WWW-Authenticate")
                    in (
                        f'Bearer realm="DayByDay", {metadata}',
                        f'Bearer realm="DayByDay", error="invalid_token", {metadata}',
                    ),
                    "Missing MCP Bearer challenge.",
                )
            if response.getheader("Content-Type", "").startswith("text/event-stream"):
                payload = next(
                    line[5:] for line in payload.splitlines() if line.startswith("data:")
                )
            return json.loads(payload) if payload else None
        finally:
            connection.close()

    def wait(self):
        for _ in range(60):
            try:
                self.request("/api/session")
                return
            except ssl.SSLCertVerificationError:
                raise SystemExit("Unexpected TLS certificate.") from None
            except (OSError, http.client.HTTPException):
                time.sleep(1)
        raise SystemExit("The test app did not become ready.")

    def rpc(self, method, params, *, status=200, headers=None, connector=False, path=None):
        response = self.request(
            path or self.address,
            {"jsonrpc": "2.0", "id": 1, "method": method, "params": params},
            status=status,
            bearer=True,
            connector=connector,
            headers={"Accept": "application/json, text/event-stream", **(headers or {})},
        )
        if status != 200:
            return None
        cli.check("result" in response, f"Unexpected JSON-RPC error in {method}.")
        return response["result"]

    def tool(self, name, *, expected=200, failure=False, **arguments):
        result = self.rpc("tools/call", {"name": name, "arguments": arguments}, status=expected)
        if result is None:
            return None
        cli.check(bool(result.get("isError")) == failure, f"Unexpected result for {name}.")
        interaction = str(uuid.UUID(result["_meta"]["interactionId"]))
        # A refusal has its message first and the stable code after it.
        text = result["content"][1 if failure else 0]["text"]
        try:
            return json.loads(text), interaction
        except json.JSONDecodeError:
            return text, interaction


def instructions(client):
    return client.rpc(
        "initialize",
        {
            "protocolVersion": "2025-11-25",
            "capabilities": {},
            "clientInfo": {"name": "fixture", "version": "1"},
        },
    )["instructions"]


def check_access(client):
    client.request("/api/session", status=403, headers={"Host": "untrusted.example"})
    client.request("/api/session", status=403, headers={"X-Forwarded-Proto": "https"})
    # The metadata of each address is public on the MCP hostname and names that address as its resource.
    metadata = "/.well-known/oauth-protected-resource"
    for path in (client.address, OTHER_ADDRESS):
        document = client.request(metadata + path, connector=True)
        cli.check(
            document["resource"] == f"https://{MCP_HOST}{path}", "Unexpected resource metadata."
        )
    for path in (metadata, metadata + client.address.upper()):
        client.request(path, connector=True, status=(403, 404))
    cli.check(
        client.browser("/api/mcp-access")
        == {"address": f"https://{MCP_HOST}{client.address}", "oAuthEnabled": True},
        "Unexpected MCP address.",
    )
    client.request("/api/mcp-access", status=401)
    for connector in (False, True):
        client.rpc("tools/list", {}, status=401, connector=connector)
    client.request("/", connector=True, status=403)
    client.request("/", connector=True, headers={"Host": WEB_HOST}, status=403)
    client.request("/", connector=True, headers={"X-Forwarded-Proto": "http"}, status=403)
    client.assistant(["planning:read", "activity:read"])
    # A token opens the user's MCP address and no other route.
    for path in (
        "/api/activity",
        "/api/planning/tasks",
        "/api/planning/calendar",
        "/api/mcp-access",
        "/api/questions",
        "/api/questions/tags",
    ):
        client.request(path, bearer=True, status=401)
        client.request(path, bearer=True, connector=True, status=403)
    for path in ("/", "/index.html", "/api/openapi/v1.json", "/api/backups"):
        client.request(path, bearer=True, connector=True, status=403)
    for path in (
        "/",
        "/?query=1",
        "/./",
        "/api/mcp",
        "/api/mcp/",
        "/api/session",
        "/api/activity",
        "/api/mcp-access",
        "/api/questions",
        "/api/backups",
        "/api/backups/upload",
    ):
        client.request(path, {}, bearer=True, connector=True, status=403)
    client.rpc("tools/list", {}, status=403, connector=True, headers={"Cookie": "fixture=1"})
    client.rpc("tools/list", {}, status=403, headers={"Origin": "https://other.example"})
    # The instructions name only the tools that a connection may use, and this one may not write.
    guidance = instructions(client)
    cli.check(
        "changes_since" in guidance and "activity_append" not in guidance,
        "Unexpected instructions for a connection that only reads.",
    )
    # The address answers on local HTTPS and on the public hostname alike.
    for connector in (False, True):
        tools = client.rpc("tools/list", {}, connector=connector)
        cli.check(
            {tool["name"] for tool in tools["tools"]}
            == {
                "tasks_list",
                "task_get",
                "task_occurrences",
                "events_list",
                "task_items_list",
                "record_history",
                "attachments_list",
                "attachment_get",
                "today_context",
                "search_all",
                "changes_since",
                "activity_list",
            },
            "Discovery exposed tools outside the selected scopes.",
        )
    client.tool("task_delete", expected=403, detail="Rejected write.")
    client.rpc("tools/list", {}, status=401, connector=True, path=OTHER_ADDRESS)
    client.rpc("tools/list", {}, status=401, path=OTHER_ADDRESS)
    # Only the canonical lower-case ID is an address, and only without a query or a trailing slash.
    for path in (
        client.address + "?query=1",
        client.address + "/",
        client.address.upper(),
        client.address.replace("-", ""),
    ):
        client.request(path, {}, bearer=True, connector=True, status=403)
    print("Checking a second connection with more scopes.")
    first = client.token
    client.assistant(SCOPES)
    for connector in (False, True):
        tools = client.rpc("tools/list", {}, connector=connector)["tools"]
        cli.check(len(tools) == TOOLS, f"Expected {TOOLS} tools, got {len(tools)}.")
    client.rpc("tools/list", {}, headers={"Authorization": "Bearer " + first})
    client.disconnect()
    client.rpc("tools/list", {}, status=401)
    client.rpc("tools/list", {}, status=401, headers={"Authorization": "Bearer " + first})
    client.assistant(SCOPES)
    cli.check("activity_append" in instructions(client), "Missing interaction instructions.")


def check_planning_and_activity(client):
    tasks, interaction = client.tool("tasks_list", detail="Check for open tasks.")
    cli.check(not tasks["tasks"], "Unexpected tasks.")
    occurrences, _ = client.tool("task_occurrences", **{"from": "2026-12-18", "to": "2026-12-19"})
    cli.check(not occurrences["occurrences"], "Unexpected task occurrences.")
    events, _ = client.tool(
        "events_list", **{"from": "2026-12-18", "to": "2026-12-19", "zone": "America/Vancouver"}
    )
    cli.check(not events["events"], "Unexpected events.")
    draft = {
        "listId": "@default",
        "title": "Synthetic private title",
        "description": "",
        "dueDate": None,
        "completed": False,
    }
    refused, _ = client.tool("task_create", task=draft, failure=True)
    cli.check(refused["code"] == "VALIDATION_ERROR", "A write without a reason was not refused.")
    # Tasks are local records now, so a refusal needs a list that does not exist.
    _, failed = client.tool(
        "task_create",
        task={**draft, "listId": "missing-list"},
        detail="Exercise a refused write.",
        failure=True,
    )
    rows = client.tool("activity_list", interactionId=failed)[0]["items"]
    cli.check(
        len(rows) == 1
        and rows[0]["status"] == "failed"
        and rows[0]["finishedUtc"]
        and draft["title"] not in json.dumps(rows),
        f"Failed operation was not recorded safely. Got {rows!r}.",
    )
    client.tool(
        "activity_append", interactionId=str(uuid.uuid4()), detail="Unknown parent.", failure=True
    )
    _, appended = client.tool(
        "activity_append", interactionId=interaction, detail="Reviewed the connection."
    )
    rows = client.tool("activity_list", interactionId=interaction)[0]["items"]
    cli.check(
        [row["id"] for row in rows] == [appended, interaction]
        and rows[0]["interactionId"] == interaction
        and rows[0]["detail"] == "Reviewed the connection."
        and rows[1]["detail"] == "Check for open tasks."
        and all(row["status"] == "succeeded" and row["finishedUtc"] for row in rows),
        "Expected the original record and its new detail.",
    )
    refused, _ = client.tool("activity_list", unknown="failed", failure=True)
    cli.check(refused["code"] == "VALIDATION_ERROR", "An unknown argument was not refused.")
    rows = client.tool("activity_list", source="mcp", action="task_create", status="failed")[0][
        "items"
    ]
    cli.check(
        len(rows) == 2
        and all(row["action"] == "task_create" and row["status"] == "failed" for row in rows),
        "Activity filters returned unexpected results.",
    )
    added = client.browser(
        "/api/activity", {"interactionId": interaction, "detail": "Verified from the browser."}
    )
    rows = client.browser(f"/api/activity?source=web&interactionId={interaction}")["items"]
    cli.check(
        len(rows) == 1 and rows[0]["id"] == added and rows[0]["source"] == "web",
        "Unexpected browser append or source.",
    )
    client.browser("/api/activity?limit=101", status=422)
    return interaction


def check_backup_restore(client, backup, question, tag_id):
    for path in ("/api/backups", f"/api/backups/{backup}/download"):
        client.request(path, bearer=True, status=401)
        client.request(path, bearer=True, connector=True, status=403)
    restore = f"/api/backups/{backup}/restore"
    confirmation = {"confirmation": "RESTORE"}
    client.request(restore, confirmation, bearer=True, connector=True, status=403)
    saved = client.browser("/api/backups")["items"][0]
    cli.check(
        saved["id"] == backup and saved["questions"] == 1,
        "Settings backup did not survive restart.",
    )
    client.browser(f"/api/questions/{question}?version=1", method="DELETE")
    client.browser("/api/questions/" + question, status=404)
    safety = client.browser(restore, confirmation)
    copies = client.browser("/api/backups")["items"]
    cli.check(
        copies[0]["id"] == safety and copies[0]["source"] == "safety" and len(copies) == 2,
        "Missing safety copy.",
    )
    restored, _ = client.tool("question_get", id=question)
    cli.check(
        restored["answer"] == "Friday"
        and restored["tags"] == ["planning"]
        and restored["tagIds"] == [tag_id],
        "Missing restored question or its tag.",
    )
    tag_path = "/api/questions/tags/" + tag_id
    client.request(tag_path, bearer=True, connector=True, status=403)
    rename = {"tag": "weekly", "revision": client.browser(tag_path)["revision"]}
    client.request(tag_path, rename, method="PUT", bearer=True, connector=True, status=403)
    client.browser(tag_path, rename, method="PUT")
    updated = client.browser("/api/questions/" + question)
    cli.check(
        updated["tagIds"] == [tag_id] and updated["tags"] == ["weekly"] and updated["version"] == 2,
        "A shared tag could not be renamed after restore.",
    )


def export_store(compose):
    # The same tar the backup command writes, read back through the S3 API of the running store.
    buffer = io.BytesIO()
    with tempfile.TemporaryFile() as stream:
        compose("run", "--rm", "--no-deps", "-T", "files", "--export-store", stdout=stream)
        stream.seek(0)
        buffer.write(stream.read())
    buffer.seek(0)
    with tarfile.open(fileobj=buffer) as archive:
        return {
            member.name: archive.extractfile(member).read()
            for member in archive.getmembers()
            if member.isfile()
        }


def check_object_store(home, compose, client, backup):
    print("Checking the object store.")
    files = export_store(compose)
    archives = {name.split("/")[2] for name in files if name.startswith("backups/")}
    cli.check(
        len(archives) == 2
        and all(name.startswith("backups/") and len(name.split("/")) == 4 for name in files)
        and all(
            f"backups/{folder}/{archive}/{part}" in files
            for folder in {name.split("/")[1] for name in files}
            for archive in archives
            for part in ("summary.json", "backup.daybyday.json")
        )
        and backup.replace("-", "") in archives,
        "The backups are not in the object store.",
    )
    # The files are private to the object store: nothing was written to the installation folder either.
    cli.check(not (home / "backups").exists(), "A backup was written to the host folder.")

    # While the store is stopped files answer 503 and nothing else breaks. When it returns, nothing was lost.
    compose("stop", "storage")
    try:
        client.browser("/api/backups", status=503)
        client.browser("/api/session")
    finally:
        compose("up", "-d", "--no-build", "--wait", "--wait-timeout", "90", "storage")
    cli.check(
        len(client.browser("/api/backups")["items"]) == 2,
        "A backup was lost across a store restart.",
    )

    # The tar moves the store to a clean one: stop nothing, import into the same bucket and read it back.
    again = export_store(compose)
    cli.check(
        set(files) == set(again),
        "The export changed unexpectedly.",
    )
    with tempfile.NamedTemporaryFile() as stream:
        with tarfile.open(fileobj=stream, mode="w") as archive:
            for name, content in again.items():
                item = tarfile.TarInfo(name)
                item.size = len(content)
                archive.addfile(item, io.BytesIO(content))
            evil = tarfile.TarInfo("../outside")
            evil.size = 1
            archive.addfile(evil, io.BytesIO(b"x"))
        stream.flush()
        stream.seek(0)
        refused = False
        try:
            compose("run", "--rm", "--no-deps", "-T", "files", "--import-store", stdin=stream)
        except Exception:
            refused = True
    cli.check(refused, "An unsafe tar entry was accepted.")
    cli.check(export_store(compose) == again, "A refused import changed the store.")


def check_admin(compose, client):
    print("Checking Admin.")
    client.browser("/api/admin/overview", status=403)
    # The first admin is chosen by someone with access to the database. It applies to the next request.
    compose(
        "exec",
        "-T",
        "-u",
        "postgres",
        "postgres",
        "psql",
        "-X",
        "-d",
        "daybyday",
        "-v",
        "ON_ERROR_STOP=1",
        "-c",
        f"UPDATE security.users SET role = 'admin' WHERE email = '{EMAIL}'",
    )
    overview = client.browser("/api/admin/overview")
    cli.check(
        overview["signupOpen"] is True
        and overview["storage"]["provider"] == "s3"
        and overview["storage"]["reachable"] is True
        and overview["storage"]["location"] == "storage:9000"
        and overview["deployment"]["mcpOrigin"] == "https://" + MCP_HOST
        and "storage-secret" not in json.dumps(overview),
        "Unexpected Admin overview.",
    )
    storage = client.browser("/api/admin/storage")
    areas = {area["name"]: area for area in storage["areas"]}
    cli.check(
        set(areas) == {"attachments", "backups", "messages"}
        and areas["backups"]["objects"] >= 4
        and areas["backups"]["unreferenced"] == 0
        and areas["attachments"]["objects"] == 0
        and areas["messages"]["objects"] == 0,
        "Unexpected Admin storage report.",
    )
    variables = {item["name"]: item for item in client.browser("/api/admin/variables")["items"]}
    cli.check(
        variables["ENV_SIGNUP"]["source"] == "default" and variables["ENV_SIGNUP"]["value"] == "1",
        "Unexpected variable.",
    )
    client.browser("/api/admin/variables/ENV_SIGNUP", {"value": "0"}, method="PUT")
    cli.check(
        client.browser("/api/users")["signupOpen"] is False,
        "A saved variable did not apply at once.",
    )
    client.browser("/api/admin/variables/ENV_SIGNUP", {"value": "maybe"}, method="PUT", status=422)
    client.browser("/api/admin/variables/NOT_A_VARIABLE", {"value": "1"}, method="PUT", status=404)
    client.browser("/api/admin/variables/ENV_SIGNUP", method="DELETE")
    cli.check(client.browser("/api/users")["signupOpen"] is True, "Reset did not apply at once.")
    # Admin changes are recorded for the admin who made them and carry no secret.
    rows = client.browser("/api/activity?action=variable_set")["items"]
    cli.check(
        len(rows) == 1 and "storage-secret" not in json.dumps(rows), "Missing Admin activity."
    )
    client.request("/api/admin/overview", bearer=True, status=401)
    client.request("/api/admin/overview", bearer=True, connector=True, status=403)


def check_web(home, client, web_host):
    remote = Client(home, web_host)
    insecure = {"Host": web_host, "X-Forwarded-Proto": "http"}
    for method in ("GET", "HEAD"):
        location = remote.request("/", connector=True, headers=insecure, method=method, status=301)
        cli.check(location == f"https://{web_host}/", "Invalid browser HTTPS redirect.")
    for path in ("/", client.address, "/api/mail/push"):
        client.request(path, {}, connector=True, headers={"X-Forwarded-Proto": "http"}, status=403)
    cli.check("<html" in remote.browser("/"), "Missing web entry.")
    remote.request(
        "/api/session", connector=True, headers={"Host": "wrong.example.com"}, status=403
    )
    remote.request(
        "/api/session",
        connector=True,
        headers={"Host": web_host, "X-Forwarded-Proto": "http"},
        status=403,
    )
    remote.request(
        "/api/questions",
        connector=True,
        headers={"Host": web_host},
        cookies=client.cookies.copy(),
        status=401,
    )
    client.request(
        "/api/questions", connector=True, headers={"Host": web_host}, bearer=True, status=403
    )
    if web_host != MCP_HOST:
        client.request("/", connector=True, status=403)
        client.request("/", {}, connector=True, headers={"Host": web_host}, bearer=True, status=403)
    remote.sign_in()
    remote.browser("/api/questions")
    remote.browser("/api/session/logout", method="POST")
    remote.browser("/api/questions", status=401)
    client.browser("/api/questions")
    # Exhaust only the anonymous entry limit. Machine credentials must still work.
    for _ in range(31):
        result = remote.request(
            "/api/session/login",
            {"provider": "google"},
            connector=True,
            headers={"Host": web_host},
            status=(403, 429),
        )
        if result["errorCode"] == "rate_limit":
            break
    else:
        raise SystemExit("Expected anonymous login attempts to be limited.")
    client.rpc("tools/list", {}, connector=True)


def check_push(client, web_host, token):
    path = "/api/mail/push"
    subscription = "projects/sample-project/subscriptions/daybyday-push"
    push = {"message": {"data": ""}, "subscription": subscription}
    headers = {"Authorization": "Bearer " + token}
    # Until an admin names the topic, the subscription and the sender, no push is accepted.
    client.request(path, push, connector=True, headers=headers, status=(401, 403))
    settings = {
        "ENV_GMAIL_TOPIC": "projects/sample-project/topics/daybyday-mail",
        "ENV_GMAIL_SUBSCRIPTION": subscription,
        "ENV_GMAIL_SERVICE_ACCOUNT": "daybyday-push@sample-project.iam.gserviceaccount.com",
    }
    for name, value in settings.items():
        client.browser("/api/admin/variables/" + name, {"value": value}, method="PUT")
    saved = {
        item["name"]: item["value"] for item in client.browser("/api/admin/variables")["items"]
    }
    cli.check(settings.items() <= saved.items(), "Push settings did not apply.")
    notice = {"emailAddress": EMAIL, "historyId": 1}
    push = {
        "message": {"data": base64.b64encode(json.dumps(notice).encode()).decode()},
        "subscription": subscription,
    }
    client.request(path, push, connector=True, status=401)
    client.request(path, push, connector=True, bearer=True, status=401)
    client.request(path + "/", push, connector=True, headers=headers, status=403)
    if web_host != MCP_HOST:
        client.request(
            path, push, connector=True, headers={**headers, "Host": web_host}, status=403
        )
    client.request(
        path, {**push, "subscription": "wrong"}, connector=True, headers=headers, status=403
    )
    # Valid and signed, no browser cookies. With no connected mailbox this is acknowledged without work.
    cli.check(client.request(path, push, connector=True, headers=headers) is True, "Push rejected.")


def check_sms(client, web_host):
    print("Checking the routes for text messages.")
    page = client.browser("/api/admin/messages/sms")
    ready = {item["code"]: item["ready"] for item in page["checks"]}
    cli.check(
        page["mode"] == "disabled"
        and page["held"] is False
        and all(ready[name] for name in ("credentials", "signing", "hostname", "installation"))
        and not ready["line"]
        and page["endpoints"]["inboundUrl"] == f"https://{MCP_HOST}/api/sms/inbound"
        and not any(value in json.dumps(page) for value in TWILIO.values()),
        "Unexpected state of text messages in Admin.",
    )
    # Outside the numbers that are reserved for fiction, which the app refuses for a real line.
    number, service = "+16045550200", "MG" + "0" * 32
    client.browser(
        "/api/admin/messages/sms/lines",
        {
            "provider": "twilio",
            "label": "Sample",
            "number": number,
            "phoneSid": "PN" + "0" * 32,
            "serviceSid": service,
        },
        status=201,
    )
    path = "/api/sms/inbound"
    message = {
        "AccountSid": TWILIO["ENV_TWILIO_ACCOUNT_SID"],
        "ApiVersion": "2010-04-01",
        "Body": "STOP",
        "From": "+14165550142",
        "MessageSid": "SM" + "0" * 32,
        "MessagingServiceSid": service,
        "NumMedia": "0",
        "NumSegments": "1",
        "To": number,
        "UnknownField": "kept in the signature",
    }

    def signed(target, fields, host=MCP_HOST):
        # What Twilio signs: the public address, then the name and value of every field in order.
        text = f"https://{host}{target}" + "".join(a + b for a, b in sorted(fields.items()))
        secret = TWILIO["ENV_TWILIO_SIGNING_SECRET"].encode()
        digest = hmac.new(secret, text.encode(), hashlib.sha1).digest()
        return {"X-Twilio-Signature": base64.b64encode(digest).decode()}

    def post(target, fields, status=200, **options):
        return client.request(target, fields, connector=True, form=True, status=status, **options)

    for target in cli.SMS_PATHS:
        refused = post(target, {"Body": ""}, 401)
        cli.check(refused["errorCode"] == "access_denied", "Unexpected refusal.")
    # Twice, as a provider that saw no answer does. Then altered, signed for another address, and on the browser host.
    for _ in range(2):
        answer = post(path, message, headers=signed(path, message))
        cli.check(answer == "<Response/>", "Unexpected answer to a signed message.")
    post(path, {**message, "Body": "START"}, 401, headers=signed(path, message))
    post(path, message, 401, headers=signed(path, message, "other.example.com"))
    post(path + "/", message, 403, headers=signed(path + "/", message))
    if web_host != MCP_HOST:
        headers = {**signed(path, message, web_host), "Host": web_host}
        post(path, message, 403, headers=headers)
    # A message that this installation never sent changes nothing.
    report = {
        "AccountSid": TWILIO["ENV_TWILIO_ACCOUNT_SID"],
        "MessageSid": "SM" + "1" * 32,
        "MessageStatus": "delivered",
    }
    target = "/api/sms/status/" + "a" * 32
    post(target, report, headers=signed(target, report))
    (line,) = client.browser("/api/admin/messages/sms")["lines"]
    cli.check(
        line["lastInboundUtc"] is not None
        and number[2:] not in json.dumps(line)
        and line["registration"] == "unverified"
        and line["optOutReady"] is False,
        "The signed message was not saved, or a new number is ready by itself.",
    )


def fixture(home):
    # Trust this certificate in the isolated test app only. The app has no egress
    # and its only peer handles both token exchange and signature verification keys.
    folder = home / "fixture"
    cli.make_dir(folder)
    cli.openssl(
        "req",
        "-new",
        "-x509",
        "-nodes",
        "-newkey",
        "rsa:2048",
        "-subj",
        "/CN=Disposable test fixture",
        "-days",
        "1",
        "-addext",
        "subjectAltName=DNS:oauth2.googleapis.com,DNS:www.googleapis.com",
        "-keyout",
        folder / "tls.key",
        "-out",
        folder / "tls.crt",
    )
    cli.write(folder / "connector.mjs", (cli.HERE / "test-connector.mjs").read_bytes())
    return folder


def run(home, *, database_only, origin_port):
    cli.create_installation(home)
    project = json.loads(cli.read(home / "config.json"))["project"]
    cli.settings(home, project)
    # The host's Google client and OpenAI settings are environment variables. The fixture values never leave this
    # disposable project, and the OpenAI key is a placeholder because nothing here calls OpenAI.
    cli.write_operator_settings(
        home,
        {
            "ENV_GOOGLE_CLIENT_ID": "fixture-2026.apps.googleusercontent.com",
            "ENV_GOOGLE_CLIENT_SECRET": "synthetic",
            "ENV_OPENAI_API_KEY": "sk-synthetic-placeholder-0000000000",
            "ENV_OPENAI_MODEL": "sample-model",
            "ENV_OPENAI_REASONING": "low",
            **TWILIO,
        },
    )
    folder = fixture(home)
    overlay = home / "test-ports.yml"
    cli.write(
        overlay,
        f"""services:
  app:
    environment:
      ENV_MCP_HOSTNAME: "{MCP_HOST}"
      ENV_MCP_PORT: "{origin_port}"
      ENV_WEB_HOSTNAME: "${{ENV_WEB_HOSTNAME:-}}"
      SSL_CERT_FILE: /run/fixture.crt
    volumes:
      - "{folder}/tls.crt:/run/fixture.crt:ro"
    networks: !override [fixture, storage, database]
    ports: !override []
  tunnel:
    image: node:24.15.0-bookworm-slim@sha256:4e6b70dd6cbfc88c8157ba19aa3d9f9cce6ba4703576d55459e45efcbc9c5f5d
    user: "{os.getuid()}:{os.getgid()}"
    command: ["node", "/fixture/connector.mjs"]
    init: true
    read_only: true
    tmpfs: ["/tmp:size=1m,nosuid,nodev,noexec,mode=1777"]
    cap_drop: [ALL]
    security_opt: ["no-new-privileges:true"]
    environment:
      ENV_MCP_PORT: "{origin_port}"
    volumes:
      - "{folder}:/fixture:ro"
    networks:
      web: {{}}
      fixture:
        aliases: [oauth2.googleapis.com, www.googleapis.com]
    ports: ["127.0.0.1:{PORT}:17443", "127.0.0.1:{MCP_PORT}:18081"]
networks:
  fixture:
    internal: true
""",
    )

    def compose(*args, **options):
        return cli.compose("-f", overlay, *args, **options)

    config = json.loads(compose("config", "--format", "json", capture=True))
    app = config["services"]["app"]
    ports = config["services"]["tunnel"]["ports"]
    cli.check(
        config["name"] == project
        and not app.get("ports")
        and set(app["networks"]) == {"fixture", "storage", "database"}
        and config["networks"]["fixture"]["internal"]
        and config["networks"]["storage"]["internal"]
        and config["networks"]["database"]["internal"]
        and not config["services"]["storage"].get("ports")
        and set(config["services"]["storage"]["networks"]) == {"storage"}
        and not config["services"]["postgres"].get("ports")
        and set(config["services"]["postgres"]["networks"]) == {"database"}
        and len(ports) == 2
        and all(port["host_ip"] == "127.0.0.1" for port in ports)
        and {int(port["published"]) for port in ports} == {PORT, MCP_PORT}
        and all(v["name"].startswith(project + "_") for v in config["volumes"].values()),
        "The disposable project is not isolated.",
    )
    # The application has no volume but the test's own certificate, and no other folder or file.
    cli.check(
        [volume["target"] for volume in app.get("volumes", [])] == ["/run/fixture.crt"]
        and app["environment"]["PGHOST"] == "postgres"
        and app["environment"]["PGUSER"] == "dayapp",
        "The application receives a folder or a file.",
    )
    cli.check(not cli.database_volume_exists(project), "The temporary project already exists.")
    try:
        compose("up", "-d", "--no-build", "--wait", "--wait-timeout", "90", "postgres")
        if database_only:
            print("Disposable PostgreSQL started and passed its health check.")
            return
        for service in ("migrate", "permissions"):
            compose("run", "--rm", "--no-deps", "-T", service)
        compose("up", "-d", "--no-build", "--wait", "--wait-timeout", "90", "storage")
        compose("up", "-d", "--no-build", "--no-deps", "app", "tunnel")
        client = Client(home)
        client.wait()
        client.sign_in()
        openai = client.browser("/api/openai")
        # Nothing was set for text messages, so they follow the settings for email.
        usual = {"ready": True, "problem": None, "model": "sample-model", "effort": "low"}
        cli.check(
            openai == {"email": usual, "sms": usual} and "sk-synthetic" not in json.dumps(openai),
            "The OpenAI settings from the environment were not reported.",
        )
        check_access(client)
        interaction = check_planning_and_activity(client)
        entry = {
            "question": "Which day is best for planning?",
            "answer": "Friday",
            "tags": ["Planning", "planning"],
        }
        question = client.browser("/api/questions", entry, status=201)
        reply = client.rpc(
            "tools/call",
            {"name": "questions_list", "arguments": {"tag": "planning"}},
            connector=True,
        )
        page = json.loads(reply["content"][0]["text"])
        cli.check(
            page["items"][0]["id"] == question and page["items"][0]["tags"] == ["planning"],
            "Missing remote question.",
        )
        backup = client.browser("/api/backups", method="POST", status=201)
        compose("stop", "app")
        compose("run", "--rm", "--no-deps", "-T", "migrate")
        web_host = WEB_HOST if origin_port == "8081" else MCP_HOST
        os.environ["ENV_WEB_HOSTNAME"] = web_host
        compose("up", "-d", "--no-build", "--no-deps", "app")
        client.wait()
        client.sign_in()
        check_web(home, client, web_host)
        token = compose("exec", "-T", "tunnel", "cat", "/tmp/push", capture=True).decode()
        rows = client.tool("activity_list", interactionId=interaction, limit=1, offset=2)[0][
            "items"
        ]
        cli.check(
            len(rows) == 1 and rows[0]["id"] == interaction, "Activity did not survive restart."
        )
        saved, _ = client.tool("question_get", id=question)
        cli.check(
            saved["answer"] == "Friday" and saved["version"] == 1,
            "Question did not survive restart.",
        )
        check_backup_restore(client, backup, question, saved["tagIds"][0])
        check_object_store(home, compose, client, backup)
        check_admin(compose, client)
        check_push(client, web_host, token)
        check_sms(client, web_host)
        print("Checking disconnection.")
        client.disconnect()
        for connector in (False, True):
            client.rpc("tools/list", {}, status=401, connector=connector)
    finally:
        compose("down", "--volumes", "--timeout", "15")
    print(
        "Disposable HTTPS, Google sign-in, password authentication, migration, Settings backup, "
        "object store, first admin, Admin, activity, OAuth, MCP, signed mail push and signed text message "
        "checks passed."
    )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--database-only", action="store_true", help="Check isolated PostgreSQL startup only."
    )
    parser.add_argument("--origin-port", choices=["8081", "8082"], default="8081")
    options = parser.parse_args()
    os.umask(0o077)
    cli.docker_ready()
    with tempfile.TemporaryDirectory(prefix=".daybyday-drill-", dir=Path.home()) as folder:
        run(
            Path(folder).resolve() / "installation",
            database_only=options.database_only,
            origin_port=options.origin_port,
        )
