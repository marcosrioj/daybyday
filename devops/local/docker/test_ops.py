"""Synthetic checks. No real accounts, home directory, Docker daemon or PostgreSQL."""

import argparse
import base64
import io
import json
import os
import sys
import tarfile
import tempfile
import unittest
import uuid
from contextlib import contextmanager
from pathlib import Path
from unittest.mock import patch

import cli


def synthetic_tunnel_token():
    fields = {
        "a": "synthetic",
        "t": str(uuid.uuid4()),
        "s": base64.b64encode(b"synthetic").decode(),
    }
    return base64.b64encode(json.dumps(fields).encode()).decode()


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

    def app(self):
        # The folder every installation has. The object store keys are generated inside it.
        if not (self.base / "app").exists():
            cli.make_dir(self.base / "app")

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

    def test_connector_has_only_its_token_and_isolated_networks(self):
        os.environ["DAY_WEB_HOSTNAME"] = "untrusted.example.com"
        cli.settings(self.base, "daybyday-" + "1" * 16)
        os.environ["DAY_MCP_HOSTNAME"] = "mcp.example.com"
        graph = json.loads(
            cli.compose("config", "--format", "json", include_tunnel=True, capture=True)
        )
        app, connector = graph["services"]["app"], graph["services"]["tunnel"]
        self.assertEqual(app["environment"]["DAY_MCP_HOSTNAME"], "mcp.example.com")
        self.assertEqual(app["environment"]["DAY_WEB_HOSTNAME"], "")
        self.assertEqual(app["environment"]["ASPNETCORE_URLS"], "https://+:8443")
        self.assertEqual(
            {(port["target"], port["host_ip"], port["published"]) for port in app["ports"]},
            {(8443, "127.0.0.1", "7443"), (1456, "127.0.0.1", "1456")},
        )
        self.assertEqual(set(app["networks"]), {"web", "mcp", "storage"})
        self.assertTrue(graph["networks"]["mcp"]["internal"])
        self.assertEqual(set(connector["networks"]), {"mcp", "egress"})
        self.assertFalse(connector.get("ports"))
        self.assertTrue(connector["read_only"])
        self.assertEqual(connector["cap_drop"], ["ALL"])
        self.assertEqual(connector["restart"], "unless-stopped")
        self.assertEqual(connector["logging"]["driver"], "none")
        self.assertRegex(
            connector["image"], r"^cloudflare/cloudflared:[0-9.]+@sha256:[0-9a-f]{64}$"
        )
        self.assertEqual(connector["environment"], {"HOME": "/tmp"})
        (token,) = connector["volumes"]
        self.assertEqual(token["source"], str(self.base / "tunnel-token"))
        self.assertTrue(token["read_only"])
        self.assertFalse(token["bind"]["create_host_path"])
        self.assertEqual(connector["command"][-3:], ["run", "--token-file", token["target"]])
        self.assertEqual(connector["healthcheck"]["test"][-2:], ["127.0.0.1:20241", "ready"])
        self.assertEqual(graph["services"]["postgres"]["network_mode"], "none")

    def test_browser_tunnel_preserves_machine_host_port_and_token(self):
        self.app()
        cli.settings(self.base, "daybyday-" + "1" * 16)
        parser = cli.command_parser()
        with (
            patch.object(cli, "HOME", self.base),
            patch("builtins.print") as output,
            patch.object(cli, "migrate"),
            patch.object(cli, "check_mounts"),
            patch.object(cli, "wait_for_tls"),
        ):
            enable = parser.parse_args(["tunnel", "web", "--hostname", "WEB.example.com"])
            disable = parser.parse_args(["tunnel", "web", "--disable"])
            with self.assertRaisesRegex(SystemExit, "Configure the Docker tunnel"):
                cli.tunnel(enable)
            token = synthetic_tunnel_token()
            cli.save_tunnel("mcp.example.com", token)
            cli.replace_private(self.base / "tunnel-port", "8082")
            for target in ("", "web.example.com", "mcp.example.com", ""):
                if target:
                    enable.hostname = target.upper()
                    cli.tunnel(enable)
                    self.assertEqual(cli.read(self.base / "tunnel-web-hostname").decode(), target)
                    self.assertIn(f"https://{target}/", str(output.call_args_list))
                else:
                    cli.tunnel(disable)
                with patch.object(cli, "compose"):
                    cli.up()
                graph = json.loads(
                    cli.compose("config", "--format", "json", include_tunnel=True, capture=True)
                )
                app = graph["services"]["app"]
                self.assertEqual(app["environment"]["DAY_WEB_HOSTNAME"], target)
                self.assertEqual(app["environment"]["DAY_MCP_HOSTNAME"], "mcp.example.com")
                self.assertEqual(app["environment"]["DAY_MCP_PORT"], "8082")
                self.assertEqual({port["target"] for port in app["ports"]}, {1456, 8443})
                self.assertEqual(cli.read(self.base / "tunnel-token").decode(), token)
                self.assertNotIn(token, str(output.call_args_list))
            enable.hostname = "https://localhost:7443/"
            with self.assertRaises(SystemExit):
                cli.tunnel(enable)
            self.assertEqual(cli.configured_web(self.base), "")
            cli.replace_private(self.base / "tunnel-web-hostname", "other.example.com:80")
            with self.assertRaises(SystemExit):
                cli.up()
            cli.tunnel(disable)
            self.assertEqual(cli.configured_web(self.base), "")

    @contextmanager
    def guided_setup(self):
        # Run the real installer decisions and app environment setup without touching Docker.
        with (
            patch.object(cli, "HOME", self.base / "install"),
            patch.object(cli, "prepare_docker"),
            patch.object(cli, "database_volume_exists", return_value=True),
            patch.object(cli, "running_services", return_value=set()),
            patch.object(cli, "build") as build,
            patch.object(cli, "issue"),
            patch.object(cli, "show_certificate"),
            patch.object(cli, "check_mounts"),
            patch.object(cli, "migrate"),
            patch.object(cli, "wait_for_tls"),
            patch.object(cli, "compose"),
            patch.object(cli, "confirm", return_value=True),
            patch.object(cli, "read_tunnel_token", return_value=synthetic_tunnel_token()),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch("builtins.input", return_value="mcp.example.com"),
            patch("builtins.print"),
        ):
            yield build

    def install(self, *options):
        args = cli.command_parser().parse_args(["start", "--owner", "owner@gmail.com", *options])
        cli.guided_start(args)
        return os.environ["DAY_WEB_HOSTNAME"]

    def test_setup_defaults_to_browser_access_with_a_new_connector(self):
        with self.guided_setup():
            self.assertEqual(self.install("--cloudflare"), "daybyday.marcoslima.ca")
            self.assertEqual(os.environ["DAY_MCP_HOSTNAME"], "mcp.example.com")
            self.assertEqual(cli.read(cli.HOME / "tunnel-web-hostname"), b"daybyday.marcoslima.ca")
            cli.tunnel(cli.command_parser().parse_args(["tunnel", "web", "--disable"]))
            self.assertEqual(self.install(), "")
            self.assertEqual(os.environ["DAY_MCP_HOSTNAME"], "mcp.example.com")
            with patch("builtins.input", return_value="RECREATE"):
                self.assertEqual(self.install("--recreate"), "")

    def test_setup_respects_explicit_opt_out_and_custom_hostname(self):
        with self.guided_setup():
            self.assertEqual(self.install("--cloudflare", "--no-web"), "")
            self.assertEqual(self.install(), "")
            cli.tunnel(
                cli.command_parser().parse_args(["tunnel", "web", "--hostname", "web.example.com"])
            )
            self.assertEqual(self.install(), "web.example.com")
            with patch("builtins.input", return_value="RECREATE"):
                self.assertEqual(self.install("--recreate"), "web.example.com")
            self.assertEqual(self.install("--no-web"), "")
            self.assertEqual(self.install(), "")

    def test_only_setup_applies_the_default_for_an_existing_connector(self):
        render = cli.compose
        with self.guided_setup() as build:
            self.assertEqual(self.install(), "")
            self.assertFalse((cli.HOME / "tunnel-web-hostname").exists())
            token = synthetic_tunnel_token()
            cli.save_tunnel("mcp.example.com", token)
            cli.write(cli.HOME / "tunnel-port", "8082")
            cli.up()
            self.assertEqual(os.environ["DAY_WEB_HOSTNAME"], "")
            build.side_effect = OSError()
            with self.assertRaises(OSError):
                self.install()
            self.assertFalse((cli.HOME / "tunnel-web-hostname").exists())
            build.side_effect = None
            self.assertEqual(self.install(), "daybyday.marcoslima.ca")
            self.assertEqual(os.environ["DAY_MCP_HOSTNAME"], "mcp.example.com")
            self.assertEqual(os.environ["DAY_MCP_PORT"], "8082")
            self.assertEqual(cli.read(cli.HOME / "tunnel-token").decode(), token)
            graph = json.loads(
                render("config", "--format", "json", include_tunnel=True, capture=True)
            )
            app = graph["services"]["app"]
            self.assertEqual(app["environment"]["DAY_WEB_HOSTNAME"], "daybyday.marcoslima.ca")
            self.assertEqual(app["environment"]["DAY_MCP_HOSTNAME"], "mcp.example.com")
            self.assertEqual(app["environment"]["DAY_MCP_PORT"], "8082")
            self.assertEqual({port["target"] for port in app["ports"]}, {1456, 8443})

    def test_setup_respects_cancellation_and_an_opt_out_during_build(self):
        with self.guided_setup() as build:
            self.install()
            cli.save_tunnel("mcp.example.com", synthetic_tunnel_token())
            with patch.object(cli, "confirm", return_value=False):
                self.install()
            self.assertFalse((cli.HOME / "tunnel-web-hostname").exists())
            disable = cli.command_parser().parse_args(["tunnel", "web", "--disable"])
            build.side_effect = lambda: cli.tunnel(disable)
            with self.assertRaisesRegex(SystemExit, "Installation changed"):
                self.install()
            self.assertEqual(cli.configured_web(cli.HOME), "")
            build.side_effect = None
            self.assertEqual(self.install(), "")

    def test_doctor_checks_anonymous_status_without_owner_information(self):
        with (
            patch.object(cli.ssl, "create_default_context"),
            patch.object(cli.http.client, "HTTPSConnection") as connect,
            patch("builtins.print") as output,
        ):
            response = connect.return_value.getresponse.return_value
            response.status = 200
            for configured in (False, True):
                response.read.return_value = json.dumps(
                    {"authenticated": False, "configured": configured, "csrf": "a" * 64}
                )
                cli.wait_for_tls(self.base)
                connect.return_value.request.assert_called_with("GET", "/api/session")
                self.assertNotIn("a" * 64, str(output.call_args_list))

    def test_tunnel_rejects_non_public_hostnames_and_invalid_credentials(self):
        for name in (
            "",
            "https://mcp.example.com",
            "localhost",
            "mcp.local",
            "mcp.localhost",
            "127.0.0.1",
            "::1",
            "mcp.example.com:8443",
            "mcp.example.com/path",
            "*.example.com",
            "a..example.com",
            "-mcp.example.com",
            "mcp-.example.com",
            "a." * 127 + "com",
            "a" * 64 + ".example.com",
            "user@mcp.example.com",
            "mcp.example.com\n",
            "mcp.example.com.",
            "mcp.éxample.com",
        ):
            with self.subTest(name=name), self.assertRaises(SystemExit):
                cli.tunnel_hostname(name)
        for token in (
            "",
            "a" * 64,
            "{}",
            "e30=",
            "A" * 4097,
            "cloudflared tunnel run --token synthetic",
        ):
            with self.assertRaisesRegex(SystemExit, "Invalid Cloudflare tunnel token"):
                cli.validate_tunnel_token(token)

    def test_tunnel_configuration_replacement_and_disable(self):
        first, second = synthetic_tunnel_token(), synthetic_tunnel_token()
        configure = argparse.Namespace(action="configure", hostname="MCP.example.com")
        token, host = self.base / "tunnel-token", self.base / "tunnel-hostname"
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "compose", return_value=b"") as compose,
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch.object(cli.getpass, "getpass", side_effect=[first, "invalid", second]) as prompt,
            patch("builtins.print") as output,
        ):
            cli.tunnel(configure)
            self.assertIn("Tunnel token", prompt.call_args.args[0])
            self.assertIn("hidden", prompt.call_args.args[0])
            self.assertIn("Ctrl+C", prompt.call_args.args[0])
            self.assertEqual(cli.read(token).decode(), first)
            self.assertEqual(cli.read(host), b"mcp.example.com")
            cli.tunnel(argparse.Namespace(action="status"))
            output.assert_any_call("External MCP uses https://mcp.example.com via http://app:8081")
            output.assert_any_call(
                "Gmail notifications use POST /api/mail/push with a Google-signed token."
            )
            self.assertIn("https://mcp.example.com/<user ID>", str(output.call_args_list))
            self.assertIn("POST / and POST /api/mcp", str(output.call_args_list))
            self.assertIn("leave Path empty", str(output.call_args_list))
            configure.hostname = "new.example.com"
            with self.assertRaises(SystemExit):
                cli.tunnel(configure)
            self.assertIn("replaces", str(output.call_args_list))
            self.assertEqual(cli.configured_tunnel(self.base), "mcp.example.com")
            self.assertEqual(cli.read(token).decode(), first)
            cli.tunnel(configure)
            self.assertEqual(cli.configured_tunnel(self.base), "new.example.com")
            self.assertEqual(cli.read(token).decode(), second)
            for secret in (first, second):
                self.assertNotIn(secret, str(output.call_args_list))
                self.assertNotIn(secret, str(compose.call_args_list))
                self.assertNotIn(secret, os.environ.values())
            token.chmod(0o644)
            with self.assertRaises(SystemExit):
                cli.configured_tunnel(self.base)
            token.unlink()
            token.symlink_to(host)
            with self.assertRaises(SystemExit):
                cli.configured_tunnel(self.base)
            cli.tunnel(argparse.Namespace(action="disable"))
            compose.assert_called_with("rm", "--stop", "--force", "tunnel", include_tunnel=True)
            self.assertEqual(cli.configured_tunnel(self.base), "")
            self.assertFalse(token.is_symlink() or host.exists())

    def test_public_route_check_uses_no_credentials_or_redirects(self):
        with patch.object(cli.http.client, "HTTPSConnection") as connect, patch("builtins.print"):
            response = connect.return_value.getresponse.return_value
            response.status = 401
            response.getheader.return_value = 'Bearer realm="DayByDay"'
            cli.check_tunnel("mcp.example.com")
            connect.return_value.request.assert_called_once_with(
                "POST", "/", body=b"{}", headers={"Content-Type": "application/json"}
            )
            self.assertEqual(connect.call_args.args, ("mcp.example.com",))
            self.assertTrue(connect.call_args.kwargs["context"].check_hostname)
            for status in (200, 302, 401, 502):
                response.status = status
                response.getheader.return_value = "Basic"
                with self.assertRaises(SystemExit):
                    cli.check_tunnel("mcp.example.com")
            self.assertEqual(connect.return_value.request.call_count, 5)
            self.assertEqual(connect.return_value.close.call_count, 5)
            response.status = 404
            with self.assertRaisesRegex(SystemExit, "POST / returned 404.*leave Path empty"):
                cli.check_tunnel("mcp.example.com")
            connect.return_value.request.side_effect = cli.socket.gaierror()
            with self.assertRaisesRegex(SystemExit, "Local DNS.*--public-dns"):
                cli.check_tunnel("mcp.example.com")

    def test_public_dns_requires_an_explicit_flag_and_checks_the_same_root(self):
        parser = cli.command_parser()
        self.assertFalse(parser.parse_args(["tunnel", "check"]).public_dns)
        args = parser.parse_args(["tunnel", "check", "--public-dns"])
        with (
            patch.object(cli, "configured_tunnel", return_value="mcp.example.com"),
            patch.object(cli, "call", return_value=b'401\nBearer realm="DayByDay"') as run,
            patch("builtins.print"),
        ):
            cli.tunnel(args)
            command = run.call_args.args
            self.assertEqual(command[:2], ("curl", "--disable"))
            self.assertEqual(command[-1], "https://mcp.example.com/")
            self.assertEqual(command[command.index("--data") + 1], "{}")
            self.assertEqual(
                command[command.index("--doh-url") + 1], "https://cloudflare-dns.com/dns-query"
            )
            self.assertFalse(
                {"--insecure", "--doh-insecure", "--location", "--cookie"} & set(command)
            )
            self.assertNotIn("Authorization", " ".join(command))
            for response in (b"302\n", b"401\nBasic", b"200\n", b"404\n", b""):
                run.return_value = response
                with self.assertRaises(SystemExit):
                    cli.tunnel(args)
            for error in (FileNotFoundError(), cli.sp.CalledProcessError(6, "curl")):
                run.side_effect = error
                with self.assertRaisesRegex(SystemExit, "curl"):
                    cli.tunnel(args)

    def test_tunnel_requires_stopped_installation_and_hidden_prompt(self):
        configure = argparse.Namespace(action="configure", hostname="mcp.example.com")
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "compose", return_value=b"app") as compose,
            patch.object(sys.stdin, "isatty", return_value=True) as tty,
            patch.object(sys.stdout, "isatty", return_value=True),
            patch("builtins.print"),
            patch.object(cli.getpass, "getpass", side_effect=cli.getpass.GetPassWarning) as prompt,
        ):
            with self.assertRaisesRegex(SystemExit, "daybyday down"):
                cli.tunnel(configure)
            compose.return_value = b""
            tty.return_value = False
            with self.assertRaisesRegex(SystemExit, "interactive"):
                cli.tunnel(configure)
            prompt.assert_not_called()
            tty.return_value = True
            with self.assertRaisesRegex(SystemExit, "private terminal"):
                cli.tunnel(configure)
            self.assertEqual(list(self.base.iterdir()), [])

    def test_block_links_cloud_and_overlapping_directories(self):
        path = self.base / "link"
        path.symlink_to(self.base)
        for unsafe in (path, self.base / "OneDrive - synthetic", cli.REPO):
            with self.assertRaises(SystemExit):
                cli.validate(unsafe, exists=False)

    def test_compose_isolates_postgres_and_limits_private_mounts(self):
        cli.settings(self.base, "daybyday-" + "1" * 16)
        graph = json.loads(
            cli.compose("--profile", "tools", "config", "--format", "json", capture=True)
        )
        services = graph["services"]
        self.assertEqual(
            set(services), {"app", "files", "migrate", "permissions", "postgres", "storage"}
        )
        for name, service in services.items():
            self.assertFalse(any("PASS" in k for k in service.get("environment", {})))
            mounts = {volume["target"]: volume for volume in service["volumes"]}
            if name not in ("app", "storage", "files"):
                self.assertFalse(service.get("ports"))
                self.assertEqual(service["network_mode"], "none")
            self.assertNotIn("/run/backups", mounts)
            if name not in ("postgres", "storage"):
                self.assertTrue(mounts["/var/run/postgresql"]["read_only"])
            if name in ("migrate", "permissions"):
                self.assertEqual(service["user"], "22017:22017")
                self.assertEqual(len(mounts), 1)
            if name == "app":
                self.assertEqual(service["environment"]["DAY_MCP_HOSTNAME"], "")
                self.assertEqual(service["environment"]["DAY_WEB_HOSTNAME"], "")
                self.assertTrue(mounts["/run/day"]["read_only"])
                self.assertEqual(mounts["/run/openai"]["source"], str(self.base / "openai"))
                self.assertEqual(service["environment"]["DAY_OPENAI_DIR"], "/run/openai")
                self.assertEqual(
                    {m for m in mounts if not mounts[m].get("read_only")},
                    {"/run/google", "/run/mcp", "/run/openai"},
                )
                # The settings the owner changes in Admin are no longer host environment, and nothing is a file path for backups.
                environment = service["environment"]
                for moved in (
                    "DAY_SIGNUP",
                    "DAY_MAX_MEMBERS",
                    "DAY_SIGNUPS_PER_HOUR",
                    "DAY_MEMBER_QUESTIONS",
                    "DAY_MEMBER_TASKS",
                    "DAY_MEMBER_EVENTS",
                    "DAY_MEMBER_BACKUPS",
                    "DAY_OAUTH",
                    "DAY_MCP_STATIC_KEY",
                    "DAY_SYNC",
                    "DAY_SYNC_WEBHOOK",
                    "DAY_SYNC_POLL_MINUTES",
                    "DAY_SYNC_PARALLEL",
                    "DAY_BACKUP_DIR",
                ):
                    self.assertNotIn(moved, environment)
                self.assertEqual(environment["DAY_STORAGE_ENDPOINT"], "http://storage:9000")
                self.assertEqual(
                    environment["DAY_STORAGE_ACCESS_KEY_FILE"], "/run/day/storage-access-key"
                )
                self.assertEqual(
                    environment["DAY_STORAGE_SECRET_KEY_FILE"], "/run/day/storage-secret-key"
                )
                self.assertFalse(
                    any("SECRET_KEY" in k and not k.endswith("_FILE") for k in environment)
                )
                self.assertEqual(set(service["networks"]), {"web", "storage"})
                self.assertIn("storage", service["depends_on"])
            if name == "storage":
                # The store has no port, no way out, no capabilities and no key in its environment.
                self.assertFalse(service.get("ports"))
                self.assertEqual(set(service["networks"]), {"storage"})
                self.assertTrue(service["read_only"])
                self.assertEqual(service["cap_drop"], ["ALL"])
                self.assertEqual(service["environment"], {"HOME": "/tmp"})
                self.assertEqual(mounts["/data"]["source"], str(self.base / "storage"))
                self.assertFalse(mounts["/data"].get("read_only"))
                for key in ("access", "secret"):
                    mount = mounts[f"/run/storage/{key}-key"]
                    self.assertEqual(mount["source"], str(self.base / f"app/storage-{key}-key"))
                    self.assertTrue(mount["read_only"])
            if name == "files":
                self.assertEqual(set(service["networks"]), {"storage"})
                self.assertEqual(
                    mounts["/run/legacy-backups"]["source"], str(self.base / "backups")
                )
                self.assertTrue(mounts["/run/legacy-backups"]["read_only"])
                self.assertTrue(mounts["/run/day"]["read_only"])
        self.assertTrue(graph["networks"]["storage"]["internal"])

    def test_up_moves_the_chatgpt_folder_of_earlier_installations(self):
        self.app()
        previous = self.base / "chatgpt"
        cli.make_dir(previous)
        cli.write(previous / "chatgpt.json", "synthetic")
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "migrate"),
            patch.object(cli, "check_mounts"),
            patch.object(cli, "compose"),
            patch.object(cli, "wait_for_tls"),
        ):
            cli.up()
        self.assertFalse(previous.exists())
        self.assertEqual(cli.read(self.base / "openai/chatgpt.json"), b"synthetic")
        self.assertEqual((self.base / "openai").stat().st_mode & 0o777, 0o700)

    def test_up_provisions_the_object_store_for_existing_installations(self):
        self.app()
        folder = self.base / "storage"
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "migrate"),
            patch.object(cli, "check_mounts"),
            patch.object(cli, "compose") as compose,
            patch.object(cli, "wait_for_tls"),
            patch("builtins.print"),
        ):
            cli.up()
            self.assertEqual(folder.stat().st_mode & 0o777, 0o700)
            self.assertEqual((self.base / "openai").stat().st_mode & 0o777, 0o700)
            access = cli.read(self.base / "app/storage-access-key")
            secret = cli.read(self.base / "app/storage-secret-key")
            self.assertRegex(access.decode(), "^[0-9a-f]{20}$")
            self.assertRegex(secret.decode(), "^[0-9a-f]{40}$")
            # The folder an earlier release used is only read, once, to copy it into the store.
            copies = [c for c in compose.call_args_list if "--import-files" in c.args]
            self.assertEqual(len(copies), 1)
            self.assertEqual(copies[0].args[:5], ("run", "--rm", "--no-deps", "-T", "files"))
            self.assertEqual(cli.read(self.base / "imported"), b"imported")
            cli.write(folder / "saved", "synthetic")
            cli.write(self.base / "openai/platform.json", "synthetic")
            cli.up()
            # Keys and data survive a second start, and the copy is not repeated.
            self.assertEqual(cli.read(self.base / "app/storage-access-key"), access)
            self.assertEqual(cli.read(self.base / "app/storage-secret-key"), secret)
            self.assertEqual(cli.read(folder / "saved"), b"synthetic")
            self.assertEqual(cli.read(self.base / "openai/platform.json"), b"synthetic")
            self.assertEqual(
                len([c for c in compose.call_args_list if "--import-files" in c.args]), 1
            )
            self.assertFalse((self.base / "exports").exists())

    def test_a_failed_copy_into_the_store_stops_startup_and_is_tried_again(self):
        self.app()
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "migrate"),
            patch.object(cli, "check_mounts"),
            patch.object(cli, "compose") as compose,
            patch.object(cli, "wait_for_tls") as ready,
            patch("builtins.print"),
        ):

            def run(*args, **kwargs):
                if "--import-files" in args:
                    raise OSError("synthetic failure")

            compose.side_effect = run
            with self.assertRaises(OSError):
                cli.up()
            ready.assert_not_called()
            self.assertFalse((self.base / "imported").exists())
            self.assertFalse(
                any(
                    call.args[:1] == ("up",) and "app" in call.args
                    for call in compose.call_args_list
                )
            )
            compose.side_effect = None
            cli.up()
            self.assertTrue((self.base / "imported").exists())

    def test_unsafe_storage_mount_stops_startup_before_migration(self):
        self.app()
        folder = self.base / "storage"
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "migrate") as migrate,
            patch.object(cli, "compose") as compose,
        ):
            folder.symlink_to(self.base)
            with self.assertRaises(SystemExit):
                cli.up()
            folder.unlink()
            folder.mkdir()
            folder.chmod(0o755)
            with self.assertRaises(SystemExit):
                cli.up()
            migrate.assert_not_called()
            compose.assert_not_called()

    def test_google_import_requires_local_web_client(self):
        (self.base / "google").mkdir()
        client_path = self.base / "download.json"
        client = {
            "client_id": "synthetic-app.apps.googleusercontent.com",
            "client_secret": "synthetic",
            "redirect_uris": ["https://localhost:7443/api/session/google/callback"],
        }
        saved = self.base / "google/google-client.json"
        with (
            patch.object(cli, "HOME", self.base),
            patch("builtins.print") as output,
            patch.object(cli, "running_services", return_value={"app"}) as running,
        ):
            client_path.write_text(json.dumps({"web": client}))
            with self.assertRaisesRegex(SystemExit, "daybyday down"):
                cli.configure_google(client_path)
            running.return_value = set()
            for invalid in (
                {"installed": client},
                {"web": {**client, "redirect_uris": []}},
                {"web": {**client, "client_secret": ""}},
                None,
            ):
                client_path.write_text(json.dumps(invalid))
                with self.assertRaises(SystemExit):
                    cli.configure_google(client_path)
                self.assertFalse(saved.exists())
                self.assertFalse((saved.parent / ".configured").exists())
            client_path.write_text(json.dumps({"web": client}))
            cli.configure_google(client_path)
            self.assertTrue((saved.parent / ".configured").exists())
            self.assertNotIn("synthetic", str(output.call_args_list))
            self.assertEqual(
                json.loads(cli.read(saved)),
                {
                    "web": {
                        "client_id": client["client_id"],
                        "client_secret": client["client_secret"],
                    }
                },
            )
            # Recover the current layout without altering the account binding or grant.
            primary = saved.parent / "primary"
            cli.make_dir(primary)
            saved.rename(primary / saved.name)
            cli.replace_private(primary / saved.name, "damaged")
            cli.write(primary / "google-owner.json", "binding")
            cli.write(primary / "google-refresh.json", "grant")
            cli.write(self.base / "tunnel-web-hostname", "web.example.com")
            with self.assertRaisesRegex(SystemExit, "https://web.example.com"):
                cli.configure_google(client_path)
            client["redirect_uris"].append("https://web.example.com/api/session/google/callback")
            client_path.write_text(json.dumps({"web": client}))
            cli.configure_google(client_path)
            self.assertFalse(saved.exists())
            self.assertEqual(
                json.loads(cli.read(primary / saved.name))["web"]["client_id"], client["client_id"]
            )
            self.assertEqual(cli.read(primary / "google-owner.json"), b"binding")
            self.assertEqual(cli.read(primary / "google-refresh.json"), b"grant")

    def test_up_remembers_damaged_legacy_configuration_after_removal(self):
        self.app()
        google = self.base / "google"
        cli.make_dir(google)
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "migrate"),
            patch.object(cli, "check_mounts"),
            patch.object(cli, "compose"),
            patch.object(cli, "wait_for_tls"),
        ):
            cli.up()
            self.assertEqual(list(google.iterdir()), [])
            cli.write(google / "google-client.json", "unreadable")
            cli.up()
            self.assertEqual(cli.read(google / "google-client.json"), b"unreadable")
            (google / "google-client.json").unlink()
            cli.up()
            self.assertTrue((google / ".configured").exists())

    def test_single_origin_setting_is_local_and_restricted(self):
        with patch.object(cli, "HOME", self.base), patch("builtins.print") as output:
            cli.save_tunnel("mcp.example.com", synthetic_tunnel_token())
            self.assertEqual(cli.tunnel_port(self.base), "8081")
            cli.tunnel(cli.command_parser().parse_args(["tunnel", "origin", "--port", "8082"]))
            self.assertEqual(cli.tunnel_port(self.base), "8082")
            self.assertIn("http://app:8082", str(output.call_args_list))
            cli.replace_private(self.base / "tunnel-port", "8443")
            with self.assertRaises(SystemExit):
                cli.tunnel_port(self.base)

    def test_owner_constraint(self):
        self.assertEqual(cli.owner_address(" Owner@Gmail.com "), "owner@gmail.com")
        for address in (
            "",
            "*@gmail.com",
            "owner@gmail.com,other@gmail.com",
            "owner@example.org",
            "owner+alias@gmail.com",
        ):
            with self.assertRaises(SystemExit):
                cli.owner_address(address)

    def test_older_installations_are_never_upgraded_in_place(self):
        with self.assertRaisesRegex(SystemExit, "--recreate"):
            cli.require_current({"project": "daybyday-" + "0" * 16})

    def test_recreate_preserves_offline_data_and_only_reuses_tls_and_connector(self):
        home = self.base / "install"
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "prepare_docker"),
            patch.object(cli, "database_volume_exists", return_value=True),
            patch.object(cli, "running_services", return_value={"app", "postgres", "tunnel"}),
            patch.object(cli, "compose") as compose,
            patch.object(cli, "show_certificate"),
            patch.object(cli, "build") as build,
            patch.object(cli, "up") as up,
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch("builtins.print"),
            patch("builtins.input", side_effect=["cancel", "RECREATE", "RECREATE"]),
        ):
            cli.create_installation(home, "first@gmail.com")
            conf = cli.load()
            cli.save_tunnel("mcp.example.com", synthetic_tunnel_token())
            cli.write(home / "app/obsolete", "synthetic")
            cli.write(home / "google/google-refresh.json", "synthetic")
            cli.write(home / "mcp/mcp.json", "synthetic")
            cli.write(home / "openai/chatgpt.json", "synthetic")
            cli.write(home / "storage/saved", "synthetic")
            args = cli.command_parser().parse_args(
                ["start", "--recreate", "--owner", "second@gmail.com"]
            )
            with self.assertRaises(SystemExit):
                cli.guided_start(args)
            build.assert_not_called()
            build.side_effect = OSError()
            with self.assertRaises(OSError):
                cli.guided_start(args)
            compose.assert_not_called()
            self.assertEqual(cli.load(), conf)
            build.side_effect = None
            cli.guided_start(args)
            compose.assert_called_once_with("down", "--remove-orphans", include_tunnel=True)
            up.assert_called_once()
            self.assertNotEqual(cli.load()["project"], conf["project"])
            old = self.base / ("install.previous-" + conf["project"])
            self.assertTrue((old / "app/obsolete").is_file())
            self.assertFalse((home / "app/obsolete").exists())
            self.assertEqual(cli.read(home / "app/owner-email"), b"second@gmail.com")
            self.assertEqual(list((home / "google").iterdir()), [])
            self.assertEqual(list((home / "mcp").iterdir()), [])
            self.assertEqual(list((home / "openai").iterdir()), [])
            self.assertEqual(list((home / "storage").iterdir()), [])
            # The tools service mounts the folder an earlier release kept backups in, so it must exist and stay empty.
            self.assertEqual(list((home / "backups").iterdir()), [])
            self.assertEqual((home / "backups").stat().st_mode & 0o777, 0o700)
            self.assertEqual(cli.read(old / "storage/saved"), b"synthetic")
            # The new installation has an object store of its own, with keys the old one never had.
            self.assertNotEqual(
                cli.read(home / "app/storage-secret-key"), cli.read(old / "app/storage-secret-key")
            )
            for item in (
                "app/tls.key",
                "app/ca.crt",
                "app/tls.crt",
                "tunnel-token",
                "tunnel-hostname",
            ):
                self.assertEqual(cli.read(home / item), cli.read(old / item))

    def test_migrations_and_permissions_are_required_before_app(self):
        self.app()
        with (
            patch.object(cli, "running_services", return_value=set()),
            patch.object(cli, "compose") as compose,
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "wait_for_tls") as ready,
        ):
            compose.side_effect = [None, None, OSError()]
            with self.assertRaises(OSError):
                cli.up()
            ready.assert_not_called()
            self.assertEqual(
                [c.args[-1] for c in compose.call_args_list], ["postgres", "migrate", "permissions"]
            )

    def test_dump_published_only_after_catalog_check(self):
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "compose") as compose,
            patch("builtins.print"),
        ):

            def run(*args, **kwargs):
                if "pg_dump" in args:
                    kwargs["stdout"].write(b"synthetic")
                elif "--export-store" in args:
                    with tarfile.open(fileobj=kwargs["stdout"], mode="w|") as archive:
                        data = b"synthetic"
                        item = tarfile.TarInfo("attachments/user/one")
                        item.size = len(data)
                        archive.addfile(item, io.BytesIO(data))
                else:
                    self.assertIn("--list", args)
                    self.assertEqual(kwargs["stdin"].read(), b"synthetic")

            compose.side_effect = [None, OSError()]
            with self.assertRaises(OSError):
                cli.backup()
            folder = self.base / "exports"
            self.assertEqual(list(folder.iterdir()), [])
            # A file export that cannot be made leaves no database export behind either.
            compose.side_effect = lambda *args, **kwargs: (
                run(*args, **kwargs)
                if "--export-store" not in args
                else (_ for _ in ()).throw(OSError())
            )
            with self.assertRaises(OSError):
                cli.backup()
            self.assertEqual(list(folder.iterdir()), [])
            compose.side_effect = run
            cli.backup()
            dump, store = sorted(folder.iterdir())
            self.assertEqual(cli.read(dump), b"synthetic")
            self.assertTrue(dump.name.endswith(".dump") and store.name.endswith(".store.tar"))
            self.assertEqual(dump.name.removesuffix(".dump"), store.name.removesuffix(".store.tar"))
            self.assertEqual(store.stat().st_mode & 0o777, 0o600)
            with tarfile.open(store) as archive:
                self.assertEqual(archive.getnames(), ["attachments/user/one"])

    def test_restore_brings_the_stored_files_back_only_from_a_trusted_export(self):
        home = self.base / "restored"
        dump = self.base / "export.dump"
        store = self.base / "export.store.tar"
        cli.write(dump, "synthetic")
        cli.write(store, "synthetic")
        calls = []
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "docker_ready"),
            patch.object(cli, "migrate"),
            patch.object(cli, "database_volume_exists", return_value=False),
            patch.object(cli, "show_certificate"),
            patch.object(cli, "compose", side_effect=lambda *a, **k: calls.append((a, k))),
            patch("builtins.print") as output,
        ):
            store.chmod(0o644)
            with self.assertRaises(SystemExit):
                cli.restore(dump, "owner@gmail.com", store)
            store.chmod(0o600)
            cli.restore(dump, "owner@gmail.com", store)
            imports = [c for c in calls if "--import-store" in c[0]]
            self.assertEqual(len(imports), 1)
            self.assertEqual(imports[0][1]["stdin"].name, str(store))
            self.assertTrue((home / "storage").is_dir())
            self.assertNotIn("not restored", str(output.call_args_list))

    def test_restore_without_a_file_export_says_what_was_left_out(self):
        home = self.base / "restored"
        dump = self.base / "export.dump"
        cli.write(dump, "synthetic")
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "docker_ready"),
            patch.object(cli, "migrate"),
            patch.object(cli, "database_volume_exists", return_value=False),
            patch.object(cli, "show_certificate"),
            patch.object(cli, "compose") as compose,
            patch("builtins.print") as output,
        ):
            cli.restore(dump, "owner@gmail.com")
            self.assertFalse(any("--import-store" in c.args for c in compose.call_args_list))
            self.assertIn("attachments and backups were not restored", str(output.call_args_list))


if __name__ == "__main__":
    unittest.main()
