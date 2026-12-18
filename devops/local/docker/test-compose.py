"""Destructive only to its own random test project. Requires local Docker."""
import http.cookiejar
import json
import os
from pathlib import Path
import secrets
import ssl
import subprocess
import time
import urllib.error
import urllib.request
import uuid

import cli

ORIGIN = "https://localhost:7443"


class Browser:
    def __init__(self, ca):
        tls = ssl.create_default_context(cafile=str(ca))
        self.client = urllib.request.build_opener(
            urllib.request.ProxyHandler({}), urllib.request.HTTPSHandler(context=tls),
            urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))

    def request(self, route, data=None):
        headers = {"Origin": ORIGIN, "Content-Type": "application/json"}
        if data is not None:
            headers["X-CSRF"] = self.request("session")["csrf"]
        request = urllib.request.Request(ORIGIN + "/api/" + route,
                                         None if data is None else json.dumps(data).encode(), headers)
        with self.client.open(request, timeout=10) as response:
            return json.load(response)

    def wait(self):
        for _ in range(30):
            try:
                return self.request("session")
            except urllib.error.URLError:
                time.sleep(1)
        raise AssertionError("Host did not start")


def check_mcp_network(home, owner, phrase, key):
    # Bind the actual connector listener, but never start cloudflared or contact a public host.
    os.environ["DAY_MCP_HOSTNAME"] = "mcp.example.com"
    cli.compose("up", "-d", "--no-deps", "--no-build", "app", include_tunnel=True)
    cli.wait_for_tls(home)
    cli.check(not owner.wait()["unlocked"], "The app must lock on restart.")
    owner.request("session/unlock", dict(passphrase=phrase))
    profile = owner.request("mcp-access")
    cli.check(profile["remoteEndpoint"] == "https://mcp.example.com/api/mcp", "MCP route mismatch.")
    cli.check(profile["enabled"], "The MCP key did not survive the restart.")
    # Send the synthetic key only on stdin to a container on the isolated MCP bridge.
    probe = """
import http.client
import sys
key = sys.stdin.read()
for route, credential, status in [('/api/mcp', '', 401), ('/api/mcp', key, 200),
                                   ('/api/session', key, 403), ('/api/mcp-access', key, 403)]:
    headers = {'Host':'mcp.example.com', 'X-Forwarded-Proto':'https', 'CF-Connecting-IP':'192.0.2.10',
               'Content-Type':'application/json', 'Accept':'application/json, text/event-stream',
               'MCP-Protocol-Version':'2025-11-25'}
    if credential:
        headers['Authorization'] = 'Bearer ' + credential
    client = http.client.HTTPConnection('app', 8081, timeout=10)
    client.request('POST', route, b'{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{}}', headers)
    response = client.getresponse()
    assert response.status == status, (route, response.status)
    if status == 401:
        assert response.getheader('WWW-Authenticate') == 'Bearer realm="DayByDay"'
    if status == 200:
        payload = response.read()
        assert b'today_get' in payload and b'items_list' not in payload
    client.close()
"""
    cli.call("docker", "run", "--rm", "-i", "--read-only", "--cap-drop=ALL",
             "--network", os.environ["DAY_PROJECT"] + "_mcp", "--entrypoint", "python3",
             cli.IMAGE, "-IB", "-c", probe, data=key.encode())
    print("MCP-only bridge, public route challenge and credential reuse across restart OK")


def main():
    os.umask(0o077)
    cli.check(cli.port_free(), "The test requires port 7443 to be free.")
    cli.docker_ready()
    cli.build()
    with cli.compose_tempdir("day host ") as directory:
        root = Path(directory).resolve()
        home, backups, kit = (root / name for name in ("installation", "back ups", "local/kit"))
        proof = cli.prepare(home, backups, kit, 6)
        ca = home / "app/ca.crt"
        owner = Browser(ca)
        title = "fixture-" + secrets.token_hex(12)
        phrase = secrets.token_hex(32)
        cli.load(home)

        def run(*args, capture=False):
            return cli.call(cli.REPO / "daybyday", *args, capture=capture)

        def expect_backup_blocked(hint):
            try:
                cli.call(cli.REPO / "daybyday", "backup", capture=True, stderr=subprocess.PIPE)
            except subprocess.CalledProcessError as error:
                cli.check(not error.stdout and hint in error.stderr and b"operation_failed" not in error.stderr,
                          "Expected an actionable backup message without a request ID.")
            else:
                raise AssertionError("Backup accepted before the installation was ready.")

        try:
            run("setup")
            run("doctor")
            expect_backup_blocked(b"./daybyday up")
            run("migrate")
            expect_backup_blocked(b"backup worker")
            run("up")
            for command in ("migrate", "up"):
                try:
                    cli.call(cli.REPO / "daybyday", command, stderr=subprocess.PIPE)
                except subprocess.CalledProcessError as error:
                    cli.check(b"./daybyday down" in error.stderr, "Unexpected migration failure.")
                else:
                    raise AssertionError("Migration allowed while services were running.")
            binding = cli.compose("port", "app", "8443", capture=True).decode().strip()
            cli.check(binding == "127.0.0.1:7443", "The port was published on an unexpected interface.")
            cli.check(not owner.wait()["initialized"], "The installation was already initialized.")
            expect_backup_blocked(b"create your vault")
            cli.check(not cli.compose("run", "--rm", "--no-deps", "-T", "backup", "status",
                                      capture=True).strip(), "Backup queued without an owner.")
            owner.request("session/setup", dict(bootstrap=proof, passphrase=phrase,
                                                recoveryKey=cli.read(kit / "key").decode()))
            owner.request("planning/tasks", dict(id=str(uuid.uuid4()), title=title))
            try:
                Browser(ca).request("planning/tasks")
            except urllib.error.HTTPError as error:
                cli.check(error.code == 401, "Unexpected status for an anonymous request.")
            else:
                raise AssertionError("Anonymous access")
            key = owner.request("mcp-access", dict(passphrase=phrase, enabled=True, scopes=["today:read"],
                                                   expectedKeyId=None, expiresInDays=30))
            run("lock")
            for _ in range(10):
                if not owner.request("session")["unlocked"]:
                    break
                time.sleep(1)
            else:
                raise AssertionError("Manual lock did not revoke session")
            run("down")
            expect_backup_blocked(b"./daybyday up")
            run("up")
            cli.check(not owner.wait()["unlocked"], "The session survived a restart.")
            owner.request("session/unlock", dict(passphrase=phrase))
            cli.check(owner.request("planning/tasks")[0]["title"] == title, "The task did not persist.")
            cli.compose("stop", "app")
            identifier = str(uuid.UUID(run("backup", capture=True).decode().strip()))
            for _ in range(90):
                if (backups / f"{identifier}.json").exists():
                    break
                time.sleep(1)
            run("status")
            run("verify", identifier)
            kit = kit.rename(root / "moved kit")
            run("restore", "--dry-run", identifier, "--kit", kit)
            run("retention")
            check_mcp_network(home, owner, phrase, key)
            logs = cli.compose("logs", capture=True, include_tunnel=True)
            cli.check(title.encode() not in logs and key.encode() not in logs, "Private data found in logs.")
            print("Docker acceptance OK")
        finally:
            cli.load(home)
            cli.compose("down", "--volumes", include_tunnel=True)


if __name__ == "__main__":
    main()
