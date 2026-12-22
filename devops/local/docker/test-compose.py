"""Exercise the built images using one temporary Compose project and synthetic credentials."""

import argparse
import base64
import hashlib
import http.client
import io
import json
import os
import ssl
import tarfile
import tempfile
import time
import uuid
from http.cookies import SimpleCookie
from pathlib import Path
from urllib.parse import parse_qs, urlencode, urlsplit

import cli

PORT = 17443
AUTHORITY = "localhost:7443"
MCP_PORT = 18081
MCP_HOST = "mcp.example.com"
WEB_HOST = "web.example.com"
# The owner's fixed ID, and the address every user has: the MCP hostname and their own ID.
OWNER_ID = "00000000-0000-4000-8000-0000000d4b01"
OWNER_ADDRESS = "/" + OWNER_ID
OTHER_ADDRESS = "/6f1c0f5e-2b7a-4d49-9a43-0d9b8a6c1e22"
SCOPES = tuple(
    f"{name}:{mode}" for name in ("planning", "activity", "knowledge") for mode in ("read", "write")
)


class Client:
    def __init__(self, home, host=AUTHORITY):
        self.tls = ssl.create_default_context(cafile=str(home / "app/ca.crt"))
        self.host = host
        self.cookies = {}
        self.key = None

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

    def sign_in(self, *, setup=False):
        state = self.browser("/api/session")
        cli.check(
            state["authenticated"] is False
            and state["configured"] is not setup
            and not state["email"]
            and state["csrf"] == self.cookies["__Host-Anti"],
            "Unexpected anonymous session.",
        )
        self.browser("/api/questions", status=401)
        self.browser("/api/backups", status=401)
        self.browser("/api/openapi/v1.json", status=401)
        self.browser("/api/mcp-access", {}, status=401)
        if setup:
            url = self.browser(
                "/api/session/setup",
                {
                    "clientId": "fixture-2026.apps.googleusercontent.com",
                    "clientSecret": "synthetic",
                },
            )
            destination = "/#/today"
        else:
            destination = "/#/questions"
            url = self.browser("/api/session/login", {"returnTo": destination})
        query = parse_qs(urlsplit(url).query)
        cli.check(
            query["redirect_uri"] == [f"https://{self.host}/api/session/google/callback"]
            and query["code_challenge_method"] == ["S256"]
            and (setup or query["scope"] == ["openid email"]),
            "Unexpected Google redirect, scope or PKCE method.",
        )
        code = "~".join((query["nonce"][0], query["code_challenge"][0], self.host))
        callback = "/api/session/google/callback?" + urlencode(
            {"state": query["state"][0], "code": code}
        )
        cli.check(self.browser(callback, status=302) == destination, "Synthetic sign-in failed.")
        cli.check(self.browser("/api/session")["authenticated"], "Missing browser session.")
        if setup:
            self.browser("/api/session/google", method="DELETE")
        cli.check(not self.browser("/api/session")["connected"], "Unexpected integration grant.")

    def issue(self, scopes):
        previous = self.browser("/api/mcp-access")
        draft = {"scopes": scopes, "expectedKeyId": previous["keyId"]}
        self.key = self.browser("/api/mcp-access", draft)
        status = self.browser("/api/mcp-access")
        cli.check(
            status["enabled"]
            and sorted(status["scopes"]) == sorted(scopes)
            and status["keyId"] != previous["keyId"]
            and self.key not in json.dumps(status),
            "Key status mismatch or secret disclosure.",
        )
        self.browser("/api/mcp-access", draft, status=409)
        return status["keyId"]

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
                request_headers["Content-Type"] = "application/json"
            if bearer and self.key:
                request_headers["Authorization"] = "Bearer " + self.key
            connection.request(
                method or ("GET" if body is None else "POST"),
                path,
                json.dumps(body).encode() if body is not None else None,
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
            if response.getheader("Content-Type", "").startswith("text/html"):
                return payload
            address = path.startswith("/") and path in (OWNER_ADDRESS, OTHER_ADDRESS)
            if (
                path == "/api/mcp" or (connector and path == "/") or address
            ) and response.status == 401:
                # An address points to its own metadata. The legacy ones point to the owner's.
                suffix = path if address else ""
                metadata = (
                    "resource_metadata="
                    f'"https://{MCP_HOST}/.well-known/oauth-protected-resource{suffix}"'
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
            path or ("/" if connector else "/api/mcp"),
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
        if failure:
            return None, interaction
        text = result["content"][0]["text"]
        try:
            return json.loads(text), interaction
        except json.JSONDecodeError:
            return text, interaction


def check_access(client):
    client.request("/api/session", status=403, headers={"Host": "untrusted.example"})
    client.request("/api/session", status=403, headers={"X-Forwarded-Proto": "https"})
    # The metadata of each address is public on the MCP hostname and names that address as its resource.
    for path, resource in (
        ("/.well-known/oauth-protected-resource", f"https://{MCP_HOST}"),
        (
            "/.well-known/oauth-protected-resource" + OTHER_ADDRESS,
            f"https://{MCP_HOST}{OTHER_ADDRESS}",
        ),
    ):
        document = client.request(path, connector=True)
        cli.check(document["resource"] == resource, f"Unexpected resource metadata for {path}.")
    client.request(
        "/.well-known/oauth-protected-resource/" + OWNER_ID.upper(),
        connector=True,
        status=(403, 404),
    )
    initial = client.browser("/api/mcp-access")
    cli.check(
        initial
        == {
            "enabled": False,
            "scopes": [],
            "keyId": None,
            "remoteEndpoint": f"https://{MCP_HOST}{OWNER_ADDRESS}",
            "staticKeyEnabled": True,
            "oAuthEnabled": True,
        },
        f"Expected no initial key and a configured test endpoint. Got {initial!r}.",
    )
    client.request("/api/mcp-access", {}, status=401)
    client.request("/api/mcp-access", {}, cookies=client.cookies, status=403)
    client.browser("/api/mcp-access", {"scopes": [], "expectedKeyId": None}, status=422)
    client.rpc("tools/list", {}, status=401)
    client.rpc("tools/list", {}, status=401, connector=True)
    client.rpc("tools/list", {}, status=401, connector=True, path="/api/mcp")
    client.request("/", connector=True, status=403)
    client.request("/", connector=True, headers={"Host": WEB_HOST}, status=403)
    client.request("/", connector=True, headers={"X-Forwarded-Proto": "http"}, status=403)
    first_id = client.issue(["planning:read", "activity:read"])
    client.request("/", {}, bearer=True, status=401)
    client.request("/api/activity", bearer=True)
    client.request("/api/activity", {}, bearer=True, status=403)
    client.request(
        "/api/activity", headers={"Origin": f"https://{AUTHORITY}"}, bearer=True, status=401
    )
    client.request("/api/activity", headers={"Cookie": "fixture=1"}, bearer=True, status=401)
    for path in ("/api/planning/google-tasks", "/api/planning/calendar", "/api/mcp-access"):
        client.request(path, bearer=True, status=401)
    for path in ("/api/questions", "/api/questions/tags"):
        client.request(path, bearer=True, status=403)
        client.request(path, bearer=True, connector=True, status=403)
    for path in ("/", "/index.html", "/api/openapi/v1.json", "/api/backups"):
        client.request(path, bearer=True, connector=True, status=403)
    for path in (
        "/?query=1",
        "/./",
        "/api/mcp?query=1",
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
    result = client.rpc(
        "initialize",
        {
            "protocolVersion": "2025-11-25",
            "capabilities": {},
            "clientInfo": {"name": "fixture", "version": "1"},
        },
    )
    cli.check("activity_append" in result["instructions"], "Missing interaction instructions.")
    # Exercise local HTTPS, the public root and the compatible path used by older clients, and the owner's own
    # address on both listeners. The static key is the owner's, so another user's address refuses it.
    for connector, path in (
        (False, "/api/mcp"),
        (True, "/"),
        (True, "/api/mcp"),
        (True, OWNER_ADDRESS),
        (False, OWNER_ADDRESS),
    ):
        tools = client.rpc("tools/list", {}, connector=connector, path=path)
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
                "sync_status",
                "sync_conflicts",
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
        OWNER_ADDRESS + "?query=1",
        OWNER_ADDRESS + "/",
        OWNER_ADDRESS.upper(),
        "/" + OWNER_ID.replace("-", ""),
    ):
        client.request(path, {}, bearer=True, connector=True, status=403)
    print("Checking scope changes after atomic key replacement.")
    old = client.key
    client.issue(SCOPES)
    client.browser("/api/mcp-access?expectedKeyId=" + first_id, method="DELETE", status=409)
    remote = client.rpc("tools/list", {}, connector=True)
    cli.check(len(remote["tools"]) == 45, "Missing remote tools.")
    cli.check(len(client.rpc("tools/list", {})["tools"]) == 45, "Incomplete tool registry.")
    client.rpc("tools/list", {}, status=401, headers={"Authorization": "Bearer " + old})


def check_planning_and_activity(client):
    tasks, interaction = client.tool("tasks_list", detail="Check for open tasks.")
    cli.check(tasks["connected"] and not tasks["tasks"], "Unexpected task source.")
    occurrences, _ = client.tool("task_occurrences", **{"from": "2026-12-18", "to": "2026-12-19"})
    cli.check(
        occurrences["connected"] and not occurrences["occurrences"],
        "Unexpected task occurrence source.",
    )
    events, _ = client.tool(
        "events_list", **{"from": "2026-12-18", "to": "2026-12-19", "zone": "America/Vancouver"}
    )
    cli.check(events["connected"] and not events["events"], "Unexpected event source.")
    draft = {
        "listId": "@default",
        "title": "Synthetic private title",
        "description": "",
        "dueDate": None,
        "completed": False,
    }
    client.tool("task_create", task=draft, expected=422)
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
    client.tool("activity_list", unknown="failed", expected=422)
    rows = client.tool("activity_list", source="mcp", action="task_create", status="failed")[0][
        "items"
    ]
    cli.check(
        len(rows) == 2
        and all(row["action"] == "task_create" and row["status"] == "failed" for row in rows),
        "Activity filters returned unexpected results.",
    )
    for source in ("web", "api"):
        body = {"interactionId": interaction, "detail": f"Verified from {source}."}
        if source == "web":
            added = client.browser("/api/activity", body)
        else:
            added = client.request("/api/activity", body, bearer=True)
        rows = client.request(
            f"/api/activity?source={source}&interactionId={interaction}", bearer=True
        )["items"]
        cli.check(
            len(rows) == 1 and rows[0]["id"] == added and rows[0]["source"] == source,
            "Unexpected local append or source.",
        )
    client.request("/api/activity?limit=101", bearer=True, status=422)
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
    # The files are private to the object store: not on the app's disk, and the app has no backup folder.
    cli.check(
        not any((home / "backups").iterdir()) if (home / "backups").exists() else True,
        "A backup was written to the host folder.",
    )

    # An upgrade from a release that kept archives in a folder: build that folder from a stored archive, then run the
    # same step that ./daybyday up runs once.
    original = next(
        name for name in files if name.endswith(f"{backup.replace('-', '')}/summary.json")
    )
    data = files[original.replace("summary.json", "backup.daybyday.json")]
    index = json.loads(files[original])
    legacy = uuid.uuid4()
    index["Summary"]["Id"] = str(legacy)
    index["Summary"]["Source"] = "upload"
    index["Digest"] = hashlib.sha256(data).hexdigest().upper()
    folder = home / "backups" / legacy.hex
    cli.make_dir(home / "backups")
    folder.mkdir(mode=0o700)
    cli.write(folder / "backup.daybyday.json", data)
    cli.write(folder / "summary.json", json.dumps(index))
    (home / "imported").unlink()
    cli.import_files(home)
    cli.check((home / "imported").exists(), "The copy into the store was not recorded.")
    listed = {item["id"]: item for item in client.browser("/api/backups")["items"]}
    cli.check(
        str(legacy) in listed and listed[str(legacy)]["questions"] == index["Summary"]["Questions"],
        "The archive of the earlier release was not copied into the store.",
    )
    client.browser(f"/api/backups/{legacy}/download")
    cli.import_files(home)
    cli.check(len(client.browser("/api/backups")["items"]) == 3, "The copy ran twice.")

    # While the store is stopped files answer 503 and nothing else breaks. When it returns, nothing was lost.
    compose("stop", "storage")
    try:
        client.browser("/api/backups", status=503)
        client.browser("/api/session")
    finally:
        compose("up", "-d", "--no-build", "--wait", "--wait-timeout", "90", "storage")
    cli.check(
        len(client.browser("/api/backups")["items"]) == 3,
        "A backup was lost across a store restart.",
    )

    # The tar moves the store to a clean one: stop nothing, import into the same bucket and read it back.
    again = export_store(compose)
    cli.check(
        set(files) <= set(again) and len(again) == len(files) + 2,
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


def check_admin(client):
    print("Checking Admin.")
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
        set(areas) == {"attachments", "backups"}
        and areas["backups"]["objects"] >= 6
        and areas["backups"]["unreferenced"] == 0
        and areas["attachments"]["pending"] == 0,
        "Unexpected Admin storage report.",
    )
    variables = {item["name"]: item for item in client.browser("/api/admin/variables")["items"]}
    cli.check(
        variables["DAY_SIGNUP"]["source"] == "default" and variables["DAY_SIGNUP"]["value"] == "1",
        "Unexpected variable.",
    )
    client.browser("/api/admin/variables/DAY_SIGNUP", {"value": "0"}, method="PUT")
    cli.check(
        client.browser("/api/users")["signupOpen"] is False,
        "A saved variable did not apply at once.",
    )
    client.browser("/api/admin/variables/DAY_SIGNUP", {"value": "maybe"}, method="PUT", status=422)
    client.browser("/api/admin/variables/NOT_A_VARIABLE", {"value": "1"}, method="PUT", status=404)
    client.browser("/api/admin/variables/DAY_SIGNUP", method="DELETE")
    cli.check(client.browser("/api/users")["signupOpen"] is True, "Reset did not apply at once.")
    # Admin changes are recorded for the owner and carry no secret.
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
    for path in ("/", "/api/mcp", "/api/mail/push"):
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
            "/api/session/login", {}, connector=True, headers={"Host": web_host}, status=(403, 429)
        )
        if result["errorCode"] == "rate_limit":
            break
    else:
        raise SystemExit("Expected anonymous login attempts to be limited.")
    client.rpc("tools/list", {}, connector=True)
    client.rpc("tools/list", {}, connector=True, path="/api/mcp")
    client.request("/api/activity", bearer=True)


def check_push(client, web_host, token):
    path = "/api/mail/push"
    settings = {
        "topic": "projects/sample-project/topics/daybyday-mail",
        "subscription": "projects/sample-project/subscriptions/daybyday-push",
        "serviceAccount": "daybyday-push@sample-project.iam.gserviceaccount.com",
        "triageEnabled": False,
        "taskListId": None,
        "zone": "UTC",
    }
    client.browser("/api/mail/settings", settings, method="PUT")
    cli.check(
        client.browser("/api/mail")["pushEndpoint"] == f"https://{MCP_HOST}{path}",
        "The web hostname changed the push audience.",
    )
    notice = {"emailAddress": "daybyday.fixture@gmail.com", "historyId": 1}
    push = {
        "message": {"data": base64.b64encode(json.dumps(notice).encode()).decode()},
        "subscription": settings["subscription"],
    }
    headers = {"Authorization": "Bearer " + token}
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
    # Valid and signed, no browser cookies. With no active watch this is acknowledged without work.
    cli.check(client.request(path, push, connector=True, headers=headers) is True, "Push rejected.")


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
    cli.create_installation(home, "daybyday.fixture@gmail.com")
    project = json.loads(cli.read(home / "config.json"))["project"]
    cli.settings(home, project)
    folder = fixture(home)
    overlay = home / "test-ports.yml"
    cli.write(
        overlay,
        f"""services:
  app:
    environment:
      DAY_MCP_HOSTNAME: "{MCP_HOST}"
      DAY_MCP_PORT: "{origin_port}"
      DAY_WEB_HOSTNAME: "${{DAY_WEB_HOSTNAME:-}}"
      SSL_CERT_FILE: /run/fixture.crt
    volumes:
      - "{folder}/tls.crt:/run/fixture.crt:ro"
    networks: !override [fixture, storage]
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
      DAY_MCP_PORT: "{origin_port}"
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
        and set(app["networks"]) == {"fixture", "storage"}
        and config["networks"]["fixture"]["internal"]
        and config["networks"]["storage"]["internal"]
        and not config["services"]["storage"].get("ports")
        and set(config["services"]["storage"]["networks"]) == {"storage"}
        and len(ports) == 2
        and all(port["host_ip"] == "127.0.0.1" for port in ports)
        and {int(port["published"]) for port in ports} == {PORT, MCP_PORT}
        and config["services"]["postgres"]["network_mode"] == "none"
        and all(v["name"].startswith(project + "_") for v in config["volumes"].values()),
        "The disposable project is not isolated.",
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
        client.sign_in(setup=True)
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
        os.environ["DAY_WEB_HOSTNAME"] = web_host
        compose("up", "-d", "--no-build", "--no-deps", "app")
        client.wait()
        client.sign_in()
        check_web(home, client, web_host)
        token = compose("exec", "-T", "tunnel", "cat", "/tmp/push", capture=True).decode()
        check_push(client, web_host, token)
        rows = client.tool("activity_list", interactionId=interaction, limit=1, offset=3)[0][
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
        check_admin(client)
        print("Checking key removal.")
        key_id = client.browser("/api/mcp-access")["keyId"]
        client.browser("/api/mcp-access?expectedKeyId=" + key_id, method="DELETE")
        client.request("/api/activity", bearer=True, status=401)
        client.rpc("tools/list", {}, status=401, connector=True)
        client.rpc("tools/list", {}, status=401)
    finally:
        compose("down", "--volumes", "--timeout", "15")
    print(
        "Disposable HTTPS, Google sign-in, peer authentication, migration, Settings backup, "
        "object store, Admin, activity, MCP and signed Gmail push checks passed."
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
