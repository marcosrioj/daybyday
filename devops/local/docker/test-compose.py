"""Exercise the built images using one temporary Compose project and synthetic credentials."""

import argparse
import http.client
import json
import os
import ssl
import tempfile
import time
import uuid
from pathlib import Path

import cli

PORT = 17443
AUTHORITY = "localhost:7443"
MCP_PORT = 18081
MCP_HOST = "mcp.example.com"
SCOPES = tuple(
    f"{name}:{mode}"
    for name in ("planning", "activity", "automation", "knowledge")
    for mode in ("read", "write")
)


class Client:
    def __init__(self, home):
        self.tls = ssl.create_default_context(cafile=str(home / "app/ca.crt"))
        self.key = None
        self.csrf = None

    def browser(self, path, body=None, *, method=None, status=200):
        return self.request(
            path,
            body,
            method=method,
            status=status,
            headers={
                "Origin": f"https://{AUTHORITY}",
                "Cookie": "__Host-Anti=" + self.csrf,
                "X-CSRF": self.csrf,
            },
        )

    def issue(self, scopes):
        previous = self.request("/api/mcp-access")
        draft = {"scopes": scopes, "expectedKeyId": previous["keyId"]}
        self.key = self.browser("/api/mcp-access", draft)
        status = self.request("/api/mcp-access")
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
                response.status == status, f"{path} returned {response.status}, expected {status}."
            )
            if (path == "/api/mcp" or (connector and path == "/")) and response.status == 401:
                cli.check(
                    response.getheader("WWW-Authenticate") == 'Bearer realm="DayByDay"',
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
                state = self.request("/api/session")
                self.csrf = state["csrf"]
                cli.check(
                    state["configured"] is False and state["connected"] is False,
                    "Expected a fresh installation with no Google credentials.",
                )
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
    initial = client.request("/api/mcp-access")
    cli.check(
        initial
        == {
            "enabled": False,
            "scopes": [],
            "keyId": None,
            "remoteEndpoint": f"https://{MCP_HOST}",
        },
        "Expected no initial key and a configured test endpoint.",
    )
    client.request("/api/mcp-access", {}, status=403)
    client.browser("/api/mcp-access", {"scopes": [], "expectedKeyId": None}, status=422)
    client.rpc("tools/list", {}, status=401)
    client.rpc("tools/list", {}, status=401, connector=True)
    client.rpc("tools/list", {}, status=401, connector=True, path="/api/mcp")
    client.request("/", connector=True, status=403)
    first_id = client.issue(["planning:read", "activity:read"])
    client.request("/", {}, bearer=True, status=403)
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
    # Exercise local HTTPS, the public root and the compatible path used by older clients.
    for connector, path in ((False, "/api/mcp"), (True, "/"), (True, "/api/mcp")):
        tools = client.rpc("tools/list", {}, connector=connector, path=path)
        cli.check(
            {tool["name"] for tool in tools["tools"]}
            == {"tasks_list", "task_occurrences", "events_list", "activity_list"},
            "Discovery exposed tools outside the selected scopes.",
        )
    client.tool("task_delete", expected=403, detail="Rejected write.")
    print("Checking scope changes after atomic key replacement.")
    old = client.key
    client.issue(SCOPES)
    client.browser("/api/mcp-access?expectedKeyId=" + first_id, method="DELETE", status=409)
    remote = client.rpc("tools/list", {}, connector=True)
    cli.check(len(remote["tools"]) == 25, "Missing remote tools.")
    cli.check(len(client.rpc("tools/list", {})["tools"]) == 25, "Incomplete tool registry.")
    client.rpc("tools/list", {}, status=401, headers={"Authorization": "Bearer " + old})


def check_planning_and_activity(client):
    tasks, interaction = client.tool("tasks_list", detail="Check for open tasks.")
    cli.check(not tasks["connected"] and not tasks["tasks"], "Unexpected task source.")
    occurrences, _ = client.tool("task_occurrences", **{"from": "2026-12-18", "to": "2026-12-19"})
    cli.check(
        not occurrences["connected"] and not occurrences["occurrences"],
        "Unexpected task occurrence source.",
    )
    events, _ = client.tool(
        "events_list", **{"from": "2026-12-18", "to": "2026-12-19", "zone": "America/Vancouver"}
    )
    cli.check(not events["connected"] and not events["events"], "Unexpected event source.")
    draft = {
        "listId": "@default",
        "title": "Synthetic private title",
        "description": "",
        "dueDate": None,
        "completed": False,
    }
    client.tool("task_create", task=draft, expected=422)
    _, failed = client.tool(
        "task_create", task=draft, detail="Exercise disconnected Tasks.", failure=True
    )
    rows, _ = client.tool("activity_list", interactionId=failed)
    cli.check(
        len(rows) == 1
        and rows[0]["status"] == "failed"
        and rows[0]["finishedUtc"]
        and draft["title"] not in json.dumps(rows),
        "Failed operation was not recorded safely.",
    )
    client.tool(
        "activity_append", interactionId=str(uuid.uuid4()), detail="Unknown parent.", failure=True
    )
    _, appended = client.tool(
        "activity_append", interactionId=interaction, detail="Reviewed the connection."
    )
    rows, _ = client.tool("activity_list", interactionId=interaction)
    cli.check(
        [row["id"] for row in rows] == [appended, interaction]
        and rows[0]["interactionId"] == interaction
        and rows[0]["detail"] == "Reviewed the connection."
        and rows[1]["detail"] == "Check for open tasks."
        and all(row["status"] == "succeeded" and row["finishedUtc"] for row in rows),
        "Expected the original record and its new detail.",
    )
    client.tool("activity_list", unknown="failed", expected=422)
    rows, _ = client.tool("activity_list", source="mcp", action="task_create", status="failed")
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
        )
        cli.check(
            len(rows) == 1 and rows[0]["id"] == added and rows[0]["source"] == source,
            "Unexpected local append or source.",
        )
    client.request("/api/activity?limit=101", bearer=True, status=422)
    return interaction


def check_simulation(client):
    routines, _ = client.tool("routines_list")
    cli.check(
        len(routines) == 3 and all(r["paused"] for r in routines), "Unexpected default routines."
    )
    run_id = str(uuid.uuid4())
    client.tool(
        "run_request",
        routineId=routines[0]["id"],
        id=run_id,
        simulate=True,
        detail="Simulate a default routine with sample tasks.",
    )
    for _ in range(20):
        runs, _ = client.tool("runs_list")
        if any(run["id"] == run_id and run["status"] == "completed" for run in runs):
            return
        time.sleep(1)
    raise SystemExit("The simulated routine did not complete.")


def check_backup_restore(client, backup, question):
    for path in ("/api/backups", f"/api/backups/{backup}/download"):
        client.request(path, bearer=True, status=401)
        client.request(path, bearer=True, connector=True, status=403)
    restore = f"/api/backups/{backup}/restore"
    confirmation = {"confirmation": "RESTORE"}
    client.request(restore, confirmation, bearer=True, connector=True, status=403)
    saved = client.request("/api/backups")["items"][0]
    cli.check(
        saved["id"] == backup and saved["runs"] == 1 and saved["questions"] == 1,
        "Settings backup did not survive restart.",
    )
    client.browser(f"/api/questions/{question}?version=1", method="DELETE")
    client.request("/api/questions/" + question, status=404)
    safety = client.browser(restore, confirmation)
    copies = client.request("/api/backups")["items"]
    cli.check(
        copies[0]["id"] == safety and copies[0]["source"] == "safety" and len(copies) == 2,
        "Missing safety copy.",
    )
    runs, _ = client.tool("runs_list")
    cli.check(
        len(runs) == 1 and runs[0]["status"] == "completed",
        "Completed run did not survive restore.",
    )
    restored, _ = client.tool("question_get", id=question)
    cli.check(
        restored["answer"] == "Friday" and restored["tags"] == ["planning"],
        "Missing restored question or its tag.",
    )


def run(home, *, database_only, origin_port):
    cli.create_installation(home, "daybyday.fixture@gmail.com")
    project = json.loads(cli.read(home / "config.json"))["project"]
    cli.settings(home, project)
    overlay = home / "test-ports.yml"
    cli.write(
        overlay,
        f"""services:
  app:
    environment:
      DAY_MCP_HOSTNAME: "{MCP_HOST}"
      DAY_MCP_PORT: "{origin_port}"
    ports: !override ["127.0.0.1:{PORT}:8443", "127.0.0.1:{MCP_PORT}:{origin_port}"]
""",
    )

    def compose(*args, **options):
        return cli.compose("-f", overlay, *args, **options)

    config = json.loads(compose("config", "--format", "json", capture=True))
    ports = config["services"]["app"]["ports"]
    cli.check(
        config["name"] == project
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
        compose("up", "-d", "--no-build", "--no-deps", "app")
        client = Client(home)
        client.wait()
        check_access(client)
        interaction = check_planning_and_activity(client)
        check_simulation(client)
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
        compose("start", "app")
        client.wait()
        rows, _ = client.tool("activity_list", interactionId=interaction, limit=1, offset=3)
        cli.check(
            len(rows) == 1 and rows[0]["id"] == interaction, "Activity did not survive restart."
        )
        saved, _ = client.tool("question_get", id=question)
        cli.check(
            saved["answer"] == "Friday" and saved["version"] == 1,
            "Question did not survive restart.",
        )
        check_backup_restore(client, backup, question)
        print("Checking key removal.")
        key_id = client.request("/api/mcp-access")["keyId"]
        client.browser("/api/mcp-access?expectedKeyId=" + key_id, method="DELETE")
        client.request("/api/activity", bearer=True, status=401)
        client.rpc("tools/list", {}, status=401, connector=True)
        client.rpc("tools/list", {}, status=401)
    finally:
        compose("down", "--volumes", "--timeout", "15")
    print(
        "Disposable HTTPS, peer authentication, migration, Settings backup, activity, MCP and "
        "simulation checks passed."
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
