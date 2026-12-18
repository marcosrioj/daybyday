"""Destructive only to its own random test project. Requires local Docker."""
import http.cookiejar
import json
import os
from pathlib import Path
import secrets
import ssl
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


def main():
    os.umask(0o077)
    cli.check(cli.port_free(), "O ensaio exige porta 7443 livre.")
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

        try:
            run("setup")
            run("doctor")
            run("up")
            binding = cli.compose("port", "app", "8443", capture=True).decode().strip()
            cli.check(binding == "127.0.0.1:7443", "Publicação em interface inesperada.")
            cli.check(not owner.wait()["initialized"], "Instalação inesperada.")
            owner.request("session/setup", dict(bootstrap=proof, passphrase=phrase,
                                                recoveryKey=cli.read(kit / "key").decode()))
            owner.request("planning/tasks", dict(id=str(uuid.uuid4()), title=title))
            try:
                Browser(ca).request("planning/tasks")
            except urllib.error.HTTPError as error:
                cli.check(error.code == 401, "Falha na recusa anônima.")
            else:
                raise AssertionError("Anonymous access")
            run("lock")
            for _ in range(10):
                if not owner.request("session")["unlocked"]:
                    break
                time.sleep(1)
            else:
                raise AssertionError("Manual lock did not revoke session")
            run("down")
            run("up")
            cli.check(not owner.wait()["unlocked"], "Sessão sobreviveu ao reinício.")
            owner.request("session/unlock", dict(passphrase=phrase))
            cli.check(owner.request("planning/tasks")[0]["title"] == title, "Tarefa não persistiu.")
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
            cli.check(title.encode() not in cli.compose("logs", capture=True), "Conteúdo em logs.")
            print("Docker acceptance OK")
        finally:
            cli.load(home)
            cli.compose("down", "--volumes")


if __name__ == "__main__":
    main()
