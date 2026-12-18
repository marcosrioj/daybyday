"""Destructive only to its own random test project. Requires local Docker."""

import base64
import errno
import http.cookiejar
import json
import os
import re
import secrets
import select
import socket
import ssl
import subprocess
import time
import urllib.error
import urllib.request
import uuid
from pathlib import Path

import cli

ORIGIN = "https://localhost:7443"
SETUP_OPTION = b"Choose a setup option [0]"
REPLACE_CODE = b"Generate a replacement setup code?"
NEW_KIT = b"Generate a new recovery kit and setup code?"
NEW_PHRASE = b"Enter a new kit passphrase"
REPEAT_PHRASE = b"Repeat the new kit passphrase"
OPEN_KIT = b"Enter the kit passphrase for recovery.dby"


def expect_setup_rejection(option, folder, *hints):
    # An invalid request must fail before a confirmation prompt.
    master, slave = os.openpty()
    try:
        result = subprocess.run(
            [cli.REPO / "daybyday", "setup-code", option, folder],
            timeout=10,
            stdin=slave,
            stdout=slave,
            stderr=slave,
            start_new_session=True,
        )
        os.set_blocking(master, False)
        output = os.read(master, 8192)
        cli.check(
            result.returncode != 0
            and REPLACE_CODE not in output
            and NEW_KIT not in output
            and all(hint in output for hint in hints),
            f"Expected setup-code {option} rejection.",
        )
    finally:
        os.close(slave)
        os.close(master)


def terminal(home, command, answers, *, hidden=(), timeout=30):
    # A separate session keeps getpass on this disposable terminal even when the caller has a TTY.
    master, slave = os.openpty()
    prompts = iter(answers)
    expected = next(prompts, None)
    output = bytearray()
    offset = 0
    try:
        with subprocess.Popen(
            command,
            env={**os.environ, "DAY_HOME": str(home)},
            stdin=slave,
            stdout=slave,
            stderr=slave,
            start_new_session=True,
        ) as process:
            os.close(slave)
            slave = None
            try:
                while True:
                    step = expected[0].decode() if expected else "completion"
                    cli.check(
                        select.select([master], [], [], timeout)[0],
                        f"Command timed out before {step}.",
                    )
                    try:
                        block = os.read(master, 8192)
                    except OSError as error:
                        if error.errno == errno.EIO:  # Linux closes a PTY with EIO.
                            break
                        raise
                    if not block:
                        break
                    output.extend(block)
                    for question in (
                        SETUP_OPTION,
                        REPLACE_CODE,
                        NEW_KIT,
                        NEW_PHRASE,
                        REPEAT_PHRASE,
                        OPEN_KIT,
                    ):
                        cli.check(
                            question not in output
                            or any(prompt == question for prompt, _ in answers),
                            "Unexpected setup or kit prompt.",
                        )
                    if REPLACE_CODE in output:
                        cli.check(
                            b"Verified the vault recovery key"
                            in output[: output.index(REPLACE_CODE)],
                            "Asked for replacement before verifying the key.",
                        )
                    if expected and expected[0] in output[offset:]:
                        os.write(master, (str(expected[1]) + "\n").encode())
                        offset = len(output)
                        expected = next(prompts, None)
                if process.wait(timeout=10) or expected is not None:
                    reason = next(
                        (
                            hint
                            for hint in (
                                "Port 7443 is in use",
                                "Check Docker",
                                "Setup cancelled",
                                "Release preparation failed",
                                "Command interrupted",
                                "configuration error",
                                "Some services stopped",
                                "Incorrect kit passphrase",
                                "cannot load cryptography",
                            )
                            if hint.encode() in output
                        ),
                        "unexpected output",
                    )
                    step = expected[0].decode() if expected else "completion"
                    raise SystemExit(f"Command failed before {step} ({reason}).")
            finally:
                if process.poll() is None:
                    process.kill()
    finally:
        if slave is not None:
            os.close(slave)
        os.close(master)
    cli.check(
        all(secret not in output for secret in hidden) and b"AGE-SECRET-KEY-" not in output,
        "Command disclosed a credential or recovery secret.",
    )
    return output


def launch_release(home, answers, *, hidden=()):
    output = terminal(home, [cli.REPO / "setup.sh"], answers, hidden=hidden, timeout=600)
    cli.check(b"Open https://localhost:7443" in output, "Missing startup confirmation.")
    cli.check(
        b"Local MCP running at https://localhost:7443/api/mcp" in output,
        "Missing MCP readiness check.",
    )
    cli.check(
        not re.search(rb"(?m)^[A-Za-z0-9+/]{43}=\r?$", output), "Setup displayed a recovery key."
    )
    code = re.search(rb"Setup code \(64 characters, shown once\)\r?\n([0-9a-f]{64})\r?\n", output)
    return code[1].decode() if code else None


def show_key(home, kit, passphrase):
    bundle = kit / "recovery.dby"
    cli.check(list(kit.iterdir()) == [bundle], "Expected a single encrypted recovery kit.")
    output = terminal(
        home,
        [cli.REPO / "daybyday", "show-key", "--kit", kit],
        [(OPEN_KIT, passphrase)],
        hidden=(passphrase.encode(),),
    )
    match = re.search(
        rb"Vault recovery key \(copy this value into the browser\)\r?\n([A-Za-z0-9+/]{43}=)\r?\n",
        output,
    )
    cli.check(match, "Missing vault recovery key.")
    contents = bundle.read_bytes()
    cli.check(
        all(
            value not in contents
            for value in (
                match[1],
                base64.b64decode(match[1]),
                passphrase.encode(),
                b"AGE-SECRET-KEY-",
            )
        ),
        "Found unencrypted recovery material.",
    )
    return match[1]


class Browser:
    def __init__(self, ca):
        tls = ssl.create_default_context(cafile=str(ca))
        self.client = urllib.request.build_opener(
            urllib.request.ProxyHandler({}),
            urllib.request.HTTPSHandler(context=tls),
            urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()),
        )

    def request(self, route, data=None):
        headers = {"Origin": ORIGIN, "Content-Type": "application/json"}
        if data is not None:
            headers["X-CSRF"] = self.request("session")["csrf"]
        request = urllib.request.Request(
            ORIGIN + "/api/" + route, None if data is None else json.dumps(data).encode(), headers
        )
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
            self.request(
                "session/setup",
                dict(bootstrap=code, passphrase=phrase, recoveryKey=recovery.decode()),
            )
        except urllib.error.HTTPError as error:
            cli.check(error.code == 401, "Unexpected status for obsolete setup credentials.")
            time.sleep(1)  # First credential failure on this host instance.
        else:
            raise AssertionError("The running host accepted obsolete setup credentials.")


def check_database_ports(*, published=True):
    container = cli.compose("ps", "--quiet", "postgres", capture=True).decode().strip()
    cli.check(container, "PostgreSQL is not running.")
    ports = json.loads(
        cli.call(
            "docker",
            "inspect",
            "--format",
            "{{json .NetworkSettings.Ports}}",
            container,
            capture=True,
        )
    )
    actual = {
        (target, binding["HostIp"], int(binding["HostPort"]))
        for target, bindings in ports.items()
        for binding in bindings or []
    }
    expected = (
        {("5432/tcp", "127.0.0.1", port) for port in cli.DATABASE_PORTS} if published else set()
    )
    cli.check(actual == expected, "Unexpected PostgreSQL port bindings.")
    if published:
        # Send only a PostgreSQL v3 startup message. Require a SCRAM challenge before any credentials.
        startup = b"\x00\x03\x00\x00user\x00dayapp\x00database\x00daybyday\x00\x00"
        for port in cli.DATABASE_PORTS:
            with (
                socket.create_connection(("127.0.0.1", port), timeout=5) as client,
                client.makefile("rb") as stream,
            ):
                client.sendall((len(startup) + 4).to_bytes(4, "big") + startup)
                header = stream.read(9)
                length = int.from_bytes(header[1:5], "big")
                cli.check(
                    header[:1] == b"R"
                    and header[5:] == b"\x00\x00\x00\x0a"
                    and 8 < length <= 512
                    and b"SCRAM-SHA-256" in stream.read(length - 8).split(b"\x00"),
                    f"Missing PostgreSQL SCRAM challenge on port {port}.",
                )
    return container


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
    cli.call(
        "docker",
        "run",
        "--rm",
        "-i",
        "--read-only",
        "--cap-drop=ALL",
        "--network",
        os.environ["DAY_PROJECT"] + "_mcp",
        "--entrypoint",
        "python3",
        cli.IMAGE,
        "-IB",
        "-c",
        probe,
        data=key.encode(),
    )
    print("MCP-only bridge, public route challenge and credential reuse across restart OK")


def check_promotion(home, identifier, kit, kit_phrase, recovery, title, hidden):
    target = home.parent / "recovered"
    destination, copies = home.parent / "recovered kit", home.parent / "recovered backups"
    password, new_phrase = secrets.token_hex(32), secrets.token_hex(32)
    try:
        output = terminal(
            home,
            [
                cli.REPO / "daybyday",
                "restore",
                "--promote",
                identifier,
                "--kit",
                kit,
                "--new-home",
                target,
                "--new-kit",
                destination,
                "--backups",
                copies,
            ],
            [
                (OPEN_KIT, kit_phrase),
                (b"Enter the full backup ID", identifier),
                (b"Enter the new vault passphrase", password),
                (b"Repeat the new vault passphrase", password),
                (NEW_PHRASE, new_phrase),
                (REPEAT_PHRASE, new_phrase),
            ],
            hidden=(*hidden, password.encode(), new_phrase.encode()),
            timeout=600,
        )
        cli.check(b"Restore and vault unlock verified." in output, "Promotion did not complete.")
        cli.check(
            show_key(target, destination, new_phrase) == recovery,
            "Promotion lost the recovery key.",
        )
        cli.load(target)
        cli.call(cli.REPO / "daybyday", "up")
        restored = Browser(target / "app/ca.crt")
        restored.request("session/unlock", dict(passphrase=password))
        cli.check(
            any(row["name"] == title for row in restored.request("automation/routines")),
            "Missing routine after promotion.",
        )
        print("Encrypted kit promotion OK")
    finally:
        if (target / "config.json").is_file():
            cli.load(target, incomplete=True)
            cli.compose("down", "--volumes")
        cli.load(home)


def main():
    os.umask(0o077)
    cli.check(cli.port_free(), "The test requires port 7443 to be free.")
    for port in cli.DATABASE_PORTS:
        cli.check(cli.port_free(port), f"The test requires port {port} to be free.")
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
                cli.check(
                    not error.stdout
                    and hint in error.stderr
                    and b"operation_failed" not in error.stderr,
                    "Expected an actionable backup message without a request ID.",
                )
            else:
                raise AssertionError("Backup accepted before the installation was ready.")

        try:
            kit.mkdir(parents=True)
            kit.chmod(0o755)
            kit_phrase = secrets.token_hex(32)
            hidden = (kit_phrase.encode(),)
            proof = launch_release(
                home,
                [
                    (b"Recovery kit folder", kit),
                    (b"Encrypted backup folder", backups),
                    (b"Hours between automatic backups", ""),
                    (NEW_PHRASE, kit_phrase),
                    (REPEAT_PHRASE, kit_phrase),
                    (b"Press Return to start", ""),
                ],
                hidden=hidden,
            )
            cli.check(proof, "Missing setup code.")
            original = cli.load(home)
            check_database_ports()
            ca = home / "app/ca.crt"
            owner = Browser(ca)
            with owner.client.open(ORIGIN + "/", timeout=10) as response:
                page = response.read()
                cli.check(
                    b"/assets/" in page and b"/src/main.tsx" not in page,
                    "Expected the published web app.",
                )
            title = "fixture-" + secrets.token_hex(12)
            phrase = secrets.token_hex(32)
            cli.compose(
                "exec",
                "-T",
                "app",
                "sh",
                "-ec",
                """
                test "$DOTNET_ENVIRONMENT" = Production
                test "$ASPNETCORE_ENVIRONMENT" = Production
                test -s /app/wwwroot/index.html
                test -s /app/DayByDay.Api.Host.dll
                test -z "$(find /app -name '*.pdb' -o -name '*.map' -o -name node_modules)"
                test -z "$(dotnet --list-sdks)"
            """,
            )
            keep_running = (b"restart the running services?", "n")
            digest = home / "app/bootstrap.sha256"
            recovery = show_key(home, kit, kit_phrase)
            hidden += (proof.encode(), recovery)
            new_kit = root / "empty kit"
            new_kit.mkdir()
            new_kit.chmod(0o755)
            expect_setup_rejection(
                "--kit",
                new_kit,
                b"folder is empty",
                os.fsencode(new_kit / "recovery.dby"),
                b"--new-kit",
            )
            cli.check(
                not launch_release(home, [keep_running, (SETUP_OPTION, "")], hidden=hidden)
                and cli.read(digest).decode() == cli.sha(proof.encode()),
                "Setup code changed without consent.",
            )
            run("down")
            run("setup")
            checked = terminal(
                home,
                [cli.REPO / "daybyday", "check-key", "--kit", kit],
                [(OPEN_KIT, kit_phrase)],
                hidden=hidden,
            )
            cli.check(
                b"Verified the vault recovery key" in checked, "Offline recovery key check failed."
            )
            run("doctor")
            expect_backup_blocked(b"./daybyday up")
            run("migrate")
            check_database_ports(published=False)
            expect_backup_blocked(b"backup worker")
            run("up")
            check_database_ports()
            print("PostgreSQL loopback ports and SCRAM challenge OK")
            for command in ("migrate", "up"):
                try:
                    cli.call(cli.REPO / "daybyday", command, stderr=subprocess.PIPE)
                except subprocess.CalledProcessError as error:
                    cli.check(b"./daybyday down" in error.stderr, "Unexpected migration failure.")
                else:
                    raise AssertionError("Migration allowed while services were running.")
            binding = cli.compose("port", "app", "8443", capture=True).decode().strip()
            cli.check(
                binding == "127.0.0.1:7443", "The port was published on an unexpected interface."
            )
            cli.check(not owner.wait()["initialized"], "The installation was already initialized.")
            expect_backup_blocked(b"create your vault")
            cli.check(
                not cli.compose(
                    "run", "--rm", "--no-deps", "-T", "backup", "status", capture=True
                ).strip(),
                "Backup queued without an owner.",
            )
            replacement = launch_release(
                home,
                [
                    keep_running,
                    (SETUP_OPTION, "1"),
                    (b"Recovery kit folder", kit),
                    (OPEN_KIT, kit_phrase),
                    (REPLACE_CODE, "y"),
                ],
                hidden=hidden,
            )
            cli.check(
                replacement
                and replacement != proof
                and cli.read(digest).decode() == cli.sha(replacement.encode()),
                "The replacement setup code was not installed.",
            )
            owner.reject_setup(proof, recovery, phrase)
            kit_phrase = secrets.token_hex(32)
            hidden += (replacement.encode(), kit_phrase.encode())
            old_files = {p: cli.sha(p.read_bytes()) for p in kit.iterdir()}
            code = launch_release(
                home,
                [
                    keep_running,
                    (SETUP_OPTION, "2"),
                    (b"New recovery kit folder", new_kit),
                    (NEW_KIT, "y"),
                    (NEW_PHRASE, kit_phrase),
                    (REPEAT_PHRASE, kit_phrase),
                ],
                hidden=hidden,
            )
            conf = cli.load(home)
            cli.check(
                code
                and code != replacement
                and cli.read(digest).decode() == cli.sha(code.encode()),
                "Missing setup code for the new kit.",
            )
            cli.check(
                old_files == {p: cli.sha(p.read_bytes()) for p in kit.iterdir()},
                "The previous kit changed.",
            )
            kit = new_kit
            (kit / "recovery.dby").chmod(0o644)
            new_recovery = show_key(home, kit, kit_phrase)
            hidden += (code.encode(), new_recovery)
            checked = terminal(
                home,
                [cli.REPO / "daybyday", "check-key", "--kit", kit],
                [(OPEN_KIT, kit_phrase)],
                hidden=hidden,
            )
            cli.check(
                new_recovery != recovery and b"Verified the vault recovery key" in checked,
                "Invalid replacement recovery key.",
            )
            pin = cli.compose("exec", "-T", "backup", "printenv", "DAY_RECIPIENT_ID", capture=True)
            cli.check(
                pin.decode().strip() == conf["recipient"] != original["recipient"],
                "The running worker did not adopt the new recipient.",
            )
            combined = terminal(
                home,
                [cli.REPO / "daybyday", "setup-code", "--kit", kit, "--show-key"],
                [(OPEN_KIT, kit_phrase), (REPLACE_CODE, "y")],
                hidden=tuple(value for value in hidden if value != new_recovery),
            )
            issued = re.search(
                rb"Setup code \(64 characters, shown once\)\r?\n([0-9a-f]{64})\r?\n", combined
            )
            cli.check(
                issued
                and combined.count(OPEN_KIT) == 1
                and combined.count(new_recovery) == 1
                and combined.index(new_recovery) > issued.end()
                and b"Repeat passphrase" in combined,
                "Expected both browser values after unlocking the kit once.",
            )
            code = issued[1].decode()
            hidden += (issued[1],)
            owner.reject_setup(code, recovery, phrase)
            key = owner.request(
                "session/setup",
                dict(bootstrap=code, passphrase=phrase, recoveryKey=new_recovery.decode()),
            )
            cli.check(
                isinstance(key, str) and re.fullmatch("[a-f0-9]{64}", key),
                "Missing initial MCP key.",
            )
            hidden += (key.encode(), phrase.encode())
            refused = root / "after signup"
            expect_setup_rejection("--new-kit", refused, b"vault already exists")
            cli.check(
                not refused.exists(), "An initialized installation created another recovery kit."
            )
            logs = cli.compose("logs", capture=True)
            cli.check(
                all(value not in logs for value in hidden), "Private data found in setup logs."
            )
            grant = owner.request("mcp-access")
            cli.check(
                grant["enabled"]
                and grant["scopes"] == ["today:read"]
                and grant["expiresUtc"] is None,
                "Unexpected default MCP permissions or expiry.",
            )
            cli.check(
                owner.request("planning/google-tasks")
                == {"connected": False, "lists": [], "tasks": []},
                "A clean installation must start without Google access.",
            )
            owner.request(
                "automation/routines",
                dict(
                    id=str(uuid.uuid4()),
                    name=title,
                    kind="weekly",
                    cron="0 8 * * *",
                    zone="America/Vancouver",
                    version=0,
                    nextUtc=[],
                    paused=True,
                ),
            )
            try:
                Browser(ca).request("planning/google-tasks")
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
            cli.check(
                b"Local MCP running at" in run("status", capture=True),
                "MCP should stay online while locked.",
            )
            run("down")
            expect_backup_blocked(b"./daybyday up")
            cli.check(
                not launch_release(home, [(b"Publish and start this release?", "y")], hidden=hidden)
                and cli.read(digest).decode() == cli.sha(code.encode()),
                "Initialized setup changed.",
            )
            cli.check(not owner.wait()["unlocked"], "The session survived a restart.")
            owner.request("session/unlock", dict(passphrase=phrase))
            cli.check(
                owner.request("mcp-access") == grant,
                "The initial MCP grant changed across restart.",
            )
            cli.check(
                any(row["name"] == title for row in owner.request("automation/routines")),
                "The routine did not persist.",
            )
            cli.compose("stop", "app")
            identifier = str(uuid.UUID(run("backup", capture=True).decode().strip()))
            for _ in range(90):
                if (backups / f"{identifier}.json").exists():
                    break
                time.sleep(1)
            cli.check(
                b"Local MCP stopped" in run("status", capture=True),
                "Unexpected MCP state with app stopped.",
            )
            run("verify", identifier)
            kit = kit.rename(root / "moved kit")
            live_database = check_database_ports()
            restored = terminal(
                home,
                [cli.REPO / "daybyday", "restore", "--dry-run", identifier, "--kit", kit],
                [(OPEN_KIT, kit_phrase)],
                hidden=hidden,
                timeout=600,
            )
            cli.check(
                b"Restore and vault unlock verified." in restored,
                "Restore verification did not complete.",
            )
            cli.check(
                check_database_ports() == live_database,
                "Restore replaced the live PostgreSQL container.",
            )
            print("Isolated restore alongside published PostgreSQL OK")
            run("retention")
            check_mcp_network(home, owner, phrase, key)
            logs = cli.compose("logs", capture=True, include_tunnel=True)
            cli.check(
                all(value not in logs for value in (*hidden, title.encode())),
                "Private data found in logs.",
            )
            run("down")
            rotated = terminal(
                home,
                [cli.REPO / "daybyday", "rotate-key", "--kit", kit],
                [(OPEN_KIT, kit_phrase), (b"Enter your current vault passphrase", phrase)],
                hidden=hidden,
                timeout=600,
            )
            cli.check(b"Data key rotated." in rotated, "Rotation did not complete.")
            run("up")
            owner.request("session/unlock", dict(passphrase=phrase))
            cli.check(
                any(row["name"] == title for row in owner.request("automation/routines")),
                "Missing routine after rotation.",
            )
            cli.check(not owner.request("mcp-access")["enabled"], "Rotation retained the MCP key.")
            print("Encrypted kit rotation OK")
            run("down")
            check_promotion(home, identifier, kit, kit_phrase, new_recovery, title, hidden)
            print("Docker acceptance OK")
        finally:
            if (home / "config.json").is_file():
                cli.load(home)
                cli.compose("down", "--volumes", include_tunnel=True)


if __name__ == "__main__":
    main()
