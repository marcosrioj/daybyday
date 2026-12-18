"""Destructive only to its own random test project. Requires local Docker."""
import errno
import http.cookiejar
import json
import os
from pathlib import Path
import re
import secrets
import select
import ssl
import subprocess
import time
import urllib.error
import urllib.request
import uuid

import cli

ORIGIN = "https://localhost:7443"
SETUP_OPTION = b"Choose a setup option [0]"
REPLACE_CODE = b"Generate a replacement setup code?"
NEW_KIT = b"Generate a new recovery kit and setup code?"


def expect_setup_rejection(option, folder, *hints):
    # An invalid request must fail before a confirmation prompt.
    master, slave = os.openpty()
    try:
        result = subprocess.run([cli.REPO / "daybyday", "setup-code", option, folder], timeout=10,
                                stdin=slave, stdout=slave, stderr=slave)
        os.set_blocking(master, False)
        output = os.read(master, 8192)
        cli.check(result.returncode != 0 and REPLACE_CODE not in output and NEW_KIT not in output
                  and all(hint in output for hint in hints), f"Expected setup-code {option} rejection.")
    finally:
        os.close(slave)
        os.close(master)


def launch_release(home, answers, *, hidden=()):
    # Keep the one-time setup code in a private pseudo-terminal, never in test logs.
    master, slave = os.openpty()
    prompts = iter(answers)
    expected = next(prompts, None)
    output = bytearray()
    try:
        with subprocess.Popen([cli.REPO / "setup.sh"], env={**os.environ, "DAY_HOME": str(home)},
                              stdin=slave, stdout=slave, stderr=slave) as process:
            os.close(slave)
            slave = None
            try:
                while True:
                    cli.check(select.select([master], [], [], 600)[0], "Setup stopped responding.")
                    try:
                        block = os.read(master, 8192)
                    except OSError as error:
                        if error.errno == errno.EIO:  # Linux closes a PTY with EIO.
                            break
                        raise
                    if not block:
                        break
                    output.extend(block)
                    for question in (SETUP_OPTION, REPLACE_CODE, NEW_KIT):
                        cli.check(question not in output or any(prompt == question for prompt, _ in answers),
                                  "Unexpected setup code recovery prompt.")
                    if REPLACE_CODE in output:
                        cli.check(b"Verified the vault recovery key" in output[:output.index(REPLACE_CODE)],
                                  "Asked for replacement before verifying the key.")
                    if expected and expected[0] in output:
                        os.write(master, (str(expected[1]) + "\n").encode())
                        expected = next(prompts, None)
                if process.wait(timeout=10) or expected is not None:
                    reason = next((hint for hint in ("Port 7443 is in use", "Check Docker", "Setup cancelled",
                                                     "Release preparation failed", "Command interrupted",
                                                     "configuration error", "Some services stopped")
                                   if hint.encode() in output), "unexpected output")
                    step = expected[0].decode() if expected else "completion"
                    raise SystemExit(f"Release launch failed before {step} ({reason}).")
            finally:
                if process.poll() is None:
                    process.kill()
    finally:
        if slave is not None:
            os.close(slave)
        os.close(master)
    cli.check(b"Open https://localhost:7443" in output, "Missing startup confirmation.")
    cli.check(b"Local MCP running at https://localhost:7443/api/mcp" in output, "Missing MCP readiness check.")
    cli.check(all(secret not in output for secret in hidden) and b"AGE-SECRET-KEY-" not in output,
              "Setup disclosed a previous credential or recovery secret.")
    code = re.search(rb"Setup code \(64 characters, shown once\)\r?\n([0-9a-f]{64})\r?\n", output)
    return code[1].decode() if code else None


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

    def reject_setup(self, code, recovery, phrase):
        try:
            self.request("session/setup", dict(bootstrap=code, passphrase=phrase, recoveryKey=recovery.decode()))
        except urllib.error.HTTPError as error:
            cli.check(error.code == 401, "Unexpected status for obsolete setup credentials.")
            time.sleep(1)  # First credential failure on this host instance.
        else:
            raise AssertionError("The running host accepted obsolete setup credentials.")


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
    with cli.compose_tempdir("day host ") as directory:
        root = Path(directory).resolve()
        home, backups, kit = (root / name for name in ("installation", "back ups", "local/kit"))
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
            proof = launch_release(home, [(b"Recovery kit folder", kit), (b"Encrypted backup folder", backups),
                                          (b"Hours between automatic backups", ""), (b"Press Return to start", "")])
            cli.check(proof, "Missing setup code.")
            original = cli.load(home)
            ca = home / "app/ca.crt"
            owner = Browser(ca)
            with owner.client.open(ORIGIN + "/", timeout=10) as response:
                page = response.read()
                cli.check(b'/assets/' in page and b'/src/main.tsx' not in page, "Expected the published web app.")
            title = "fixture-" + secrets.token_hex(12)
            phrase = secrets.token_hex(32)
            cli.compose("exec", "-T", "app", "sh", "-ec", """
                test "$DOTNET_ENVIRONMENT" = Production
                test "$ASPNETCORE_ENVIRONMENT" = Production
                test -s /app/wwwroot/index.html
                test -s /app/DayByDay.Api.Host.dll
                test -z "$(find /app -name '*.pdb' -o -name '*.map' -o -name node_modules)"
                test -z "$(dotnet --list-sdks)"
            """)
            keep_running = (b"restart the running services?", "n")
            digest = home / "app/bootstrap.sha256"
            recovery = cli.read(kit / "key")
            hidden = (proof.encode(), recovery)
            new_kit = root / "empty kit"
            new_kit.mkdir()
            expect_setup_rejection("--kit", new_kit, b"folder is empty", os.fsencode(new_kit / "key"), b"--new-kit")
            cli.check(not launch_release(home, [keep_running, (SETUP_OPTION, "")], hidden=hidden)
                      and cli.read(digest).decode() == cli.sha(proof.encode()), "Setup code changed without consent.")
            run("down")
            run("setup")
            checked = run("check-key", "--kit", kit, capture=True)
            cli.check(b"Verified the vault recovery key" in checked and recovery not in checked,
                      "Offline recovery key check failed.")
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
            replacement = launch_release(home, [keep_running, (SETUP_OPTION, "1"), (b"Recovery kit folder", kit),
                                                (REPLACE_CODE, "y")],
                                         hidden=hidden)
            cli.check(replacement and replacement != proof
                      and cli.read(digest).decode() == cli.sha(replacement.encode()),
                      "The replacement setup code was not installed.")
            owner.reject_setup(proof, recovery, phrase)
            hidden += (replacement.encode(),)
            old_files = {p: cli.sha(cli.read(p)) for p in kit.iterdir()}
            code = launch_release(home, [keep_running, (SETUP_OPTION, "2"), (b"New recovery kit folder", new_kit),
                                         (NEW_KIT, "y")], hidden=hidden)
            conf = cli.load(home)
            cli.check(code and code != replacement and cli.read(digest).decode() == cli.sha(code.encode()),
                      "Missing setup code for the new kit.")
            cli.check(old_files == {p: cli.sha(cli.read(p)) for p in kit.iterdir()}, "The previous kit changed.")
            kit = new_kit
            new_recovery = cli.read(kit / "key")
            checked = run("check-key", "--kit", kit, capture=True)
            cli.check(new_recovery != recovery and new_recovery not in checked, "Invalid replacement recovery key.")
            pin = cli.compose("exec", "-T", "backup", "printenv", "DAY_RECIPIENT_ID", capture=True)
            cli.check(pin.decode().strip() == conf["recipient"] != original["recipient"],
                      "The running worker did not adopt the new recipient.")
            owner.reject_setup(code, recovery, phrase)
            key = owner.request("session/setup", dict(bootstrap=code, passphrase=phrase,
                                                      recoveryKey=new_recovery.decode()))
            cli.check(isinstance(key, str) and re.fullmatch("[a-f0-9]{64}", key), "Missing initial MCP key.")
            hidden += (code.encode(), new_recovery, key.encode(), phrase.encode())
            refused = root / "after signup"
            expect_setup_rejection("--new-kit", refused, b"vault already exists")
            cli.check(not refused.exists(), "An initialized installation created another recovery kit.")
            logs = cli.compose("logs", capture=True)
            cli.check(all(value not in logs for value in hidden), "Private data found in setup logs.")
            grant = owner.request("mcp-access")
            cli.check(grant["enabled"] and grant["scopes"] == ["today:read"] and grant["expiresUtc"] is None,
                      "Unexpected default MCP permissions or expiry.")
            owner.request("planning/tasks", dict(id=str(uuid.uuid4()), title=title))
            try:
                Browser(ca).request("planning/tasks")
            except urllib.error.HTTPError as error:
                cli.check(error.code == 401, "Unexpected status for an anonymous request.")
            else:
                raise AssertionError("Anonymous access")
            run("lock")
            for _ in range(10):
                if not owner.request("session")["unlocked"]:
                    break
                time.sleep(1)
            else:
                raise AssertionError("Manual lock did not revoke session")
            cli.check(b"Local MCP running at" in run("status", capture=True), "MCP should stay online while locked.")
            run("down")
            expect_backup_blocked(b"./daybyday up")
            cli.check(not launch_release(home, [(b"Publish and start this release?", "y")], hidden=hidden)
                      and cli.read(digest).decode() == cli.sha(code.encode()), "Initialized setup changed.")
            cli.check(not owner.wait()["unlocked"], "The session survived a restart.")
            owner.request("session/unlock", dict(passphrase=phrase))
            cli.check(owner.request("mcp-access") == grant, "The initial MCP grant changed across restart.")
            cli.check(owner.request("planning/tasks")[0]["title"] == title, "The task did not persist.")
            cli.compose("stop", "app")
            identifier = str(uuid.UUID(run("backup", capture=True).decode().strip()))
            for _ in range(90):
                if (backups / f"{identifier}.json").exists():
                    break
                time.sleep(1)
            cli.check(b"Local MCP stopped" in run("status", capture=True), "Unexpected MCP state with app stopped.")
            run("verify", identifier)
            kit = kit.rename(root / "moved kit")
            run("restore", "--dry-run", identifier, "--kit", kit)
            run("retention")
            check_mcp_network(home, owner, phrase, key)
            logs = cli.compose("logs", capture=True, include_tunnel=True)
            cli.check(all(value not in logs for value in (*hidden, title.encode())), "Private data found in logs.")
            print("Docker acceptance OK")
        finally:
            if (home / "config.json").is_file():
                cli.load(home)
                cli.compose("down", "--volumes", include_tunnel=True)


if __name__ == "__main__":
    main()
