"""Synthetic checks. No real accounts, home directory, Docker daemon or PostgreSQL."""
import datetime as dt
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

import backup
import cli


class InfrastructureTests(unittest.TestCase):
    def setUp(self):
        previous = os.umask(0o077)
        self.addCleanup(os.umask, previous)
        tmp = tempfile.TemporaryDirectory(prefix="day test ")
        self.addCleanup(tmp.cleanup)
        self.base = Path(tmp.name).resolve()
        env = patch.dict(os.environ)
        env.start()
        self.addCleanup(env.stop)

    def test_remote_docker_rejected_and_socket_pinned(self):
        os.environ.pop("DOCKER_CONTEXT", None)
        os.environ["DOCKER_HOST"] = "ssh://host.invalid"
        with self.assertRaises(SystemExit):
            cli.local_docker()
        os.environ["DOCKER_CONTEXT"] = "fixture"
        with patch.object(cli, "call", return_value=b"tcp://host.invalid:2375"):
            with self.assertRaises(SystemExit):
                cli.local_docker()
        with patch.object(cli, "call", return_value=b"unix:///tmp/synthetic.sock"):
            cli.local_docker()
        self.assertEqual(os.environ["DOCKER_HOST"], "unix:///tmp/synthetic.sock")
        self.assertNotIn("DOCKER_CONTEXT", os.environ)

    def test_kit_missing_mount_and_same_device(self):
        with self.assertRaises(SystemExit):
            cli.confirm_kit(self.base / "missing" / "kit", self.base / "state")
        with patch.object(sys.stdin, "isatty", return_value=True):
            with patch("builtins.input", return_value=""), self.assertRaises(SystemExit):
                cli.confirm_kit(self.base / "kit", self.base / "state")
            with patch("builtins.input", return_value="MIDIA EXTERNA"):
                cli.confirm_kit(self.base / "kit", self.base / "state")
        self.assertEqual(list(self.base.iterdir()), [])

    def test_readiness_requires_trusted_tls_and_session(self):
        with (patch.object(cli.ssl, "create_default_context") as context,
              patch.object(cli.http.client, "HTTPSConnection") as connection,
              patch.object(cli.time, "sleep")):
            response = connection.return_value.getresponse.return_value
            response.status = 200
            response.read.return_value = b'{"initialized":false}'
            cli.wait_for_tls(self.base)
            context.assert_called_once_with(cafile=str(self.base / "app/ca.crt"))
            connection.return_value.request.assert_called_once_with("GET", "/api/session")
            connection.return_value.request.side_effect = cli.ssl.SSLCertVerificationError()
            with self.assertRaises(SystemExit):
                cli.wait_for_tls(self.base)

    def test_cli_private_configuration_and_local_ca(self):
        dirs = [self.base / name for name in ("state", "copies", "offline")]
        with patch.object(cli, "generate_identity", return_value=(b"synthetic", b"recipient")):
            token = cli.prepare(*dirs, 6)
        home, _, kit = dirs
        raw = cli.read(kit / "key")
        self.assertEqual(cli.sha(cli.base64.b64decode(raw)), cli.read(home / "app/recovery.sha256").decode())
        self.assertEqual(cli.sha(token.encode()), cli.read(home / "app/bootstrap.sha256").decode())
        self.assertNotIn(token, (home / "config.json").read_text())
        self.assertFalse((home / "app/sign.pem").exists())
        self.assertFalse((home / "backup/identity").exists())
        cli.load(home)
        cli.openssl("verify", "-CAfile", home / "app/ca.crt", "-verify_hostname",
                    "localhost", home / "app/tls.crt")
        for path in self.base.rglob("*"):
            self.assertEqual(path.stat().st_mode & 0o777, 0o700 if path.is_dir() else 0o600)
        with self.assertRaises(SystemExit):
            cli.prepare(*dirs, 6)

    def test_compose_no_service_leaks(self):
        cli.settings(self.base, dict(project="daybyday-tests", hours=6,
                                     backups=str(self.base / "backup path"), recipient="test"))
        graph = json.loads(cli.compose("--profile", "tools", "config", "--format", "json", capture=True))
        services = graph["services"]
        self.assertEqual(set(name for name, service in services.items() if "profiles" not in service),
                         {"app", "backup", "postgres"})
        self.assertTrue(graph["networks"]["local"]["internal"])
        options = graph["networks"]["portal"]["driver_opts"]
        self.assertEqual(options["com.docker.network.bridge.host_binding_ipv4"], "127.0.0.1")
        self.assertEqual(options["com.docker.network.bridge.enable_ip_masquerade"], "false")
        for name, service in services.items():
            self.assertNotIn("privileged", service)
            self.assertEqual(set(service["networks"]), {"local", "portal"} if name == "app" else {"local"})
            if name != "app":
                self.assertFalse(service.get("ports"))
            else:
                self.assertEqual(service["ports"][0]["host_ip"], "127.0.0.1")
                self.assertTrue(all(volume["read_only"] for volume in service["volumes"]))
            for volume in service["volumes"]:
                self.assertNotIn("docker.sock", volume["source"])
                self.assertFalse(volume["target"].startswith("/kit") and name != "recovery")
        self.assertIn("/var/lib/postgresql", [v["target"] for v in services["postgres"]["volumes"]])

    def test_block_links_cloud_and_overlapping_directories(self):
        path = self.base / "link"
        path.symlink_to(self.base)
        with self.assertRaises(SystemExit):
            cli.validate(path)
        with self.assertRaises(OSError):
            backup.regular(path)
        with self.assertRaises(SystemExit):
            cli.validate(self.base / "OneDrive - synthetic", exists=False)
        with self.assertRaises(SystemExit):
            cli.separate(self.base, self.base / "kit")
        with self.assertRaises(SystemExit):
            cli.validate(cli.REPO, private=False)

    def test_retention_keeps_union_and_last_tested_copy(self):
        now = dt.datetime.now(dt.timezone.utc)
        entries = [(now - dt.timedelta(days=n), n) for n in range(370)]
        keep = backup.retained(entries, now, [349])
        self.assertTrue(set(range(8)) <= keep)
        self.assertIn(349, keep)
        self.assertNotIn(369, keep)
        self.assertGreaterEqual(len(keep), 14)
        with self.assertRaises(ValueError):
            backup.retained([(now + dt.timedelta(days=1), 0)], now, [])

    def test_partial_dump_and_bad_sink(self):
        for producer, sink in (("raise SystemExit(1)", "import sys; sys.stdin.read()"),
                               ("print('some bytes')", "raise SystemExit(1)")):
            with self.assertRaises(ValueError):
                backup.pipe([sys.executable, "-c", producer], [sys.executable, "-c", sink])

    def test_no_publication_on_recipient_swap_or_low_space(self):
        (self.base / "recipient").write_bytes(b"recipient")
        os.environ["DAY_RECIPIENT_ID"] = "wrong"
        with (patch.object(backup, "versions", return_value=19),
              patch.object(backup, "sql", return_value="1"),
              patch.object(backup, "ROOT", self.base),
              patch.object(backup, "CONFIG", self.base),
              patch.object(backup.shutil, "disk_usage") as disk):
            disk.return_value.free = 0
            with self.assertRaises(ValueError):
                backup.create("test")
            disk.assert_not_called()
            os.environ["DAY_RECIPIENT_ID"] = cli.sha(b"recipient")
            with self.assertRaises(ValueError):
                backup.create("test")
            disk.assert_called_once()
        self.assertEqual(len(list(self.base.iterdir())), 1)


if __name__ == "__main__":
    unittest.main()
