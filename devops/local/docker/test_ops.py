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
        os.environ["ENV_WEB_HOSTNAME"] = "untrusted.example.com"
        cli.settings(self.base, "daybyday-" + "1" * 16)
        os.environ["ENV_MCP_HOSTNAME"] = "mcp.example.com"
        graph = json.loads(
            cli.compose("config", "--format", "json", include_tunnel=True, capture=True)
        )
        app, connector = graph["services"]["app"], graph["services"]["tunnel"]
        self.assertEqual(app["environment"]["ENV_MCP_HOSTNAME"], "mcp.example.com")
        self.assertEqual(app["environment"]["ENV_WEB_HOSTNAME"], "")
        self.assertEqual(app["environment"]["ASPNETCORE_URLS"], "https://+:8443")
        self.assertEqual(
            {(port["target"], port["host_ip"], port["published"]) for port in app["ports"]},
            {(8443, "127.0.0.1", "7443")},
        )
        self.assertEqual(set(app["networks"]), {"web", "mcp", "storage", "database"})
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
        self.assertEqual(set(graph["services"]["postgres"]["networks"]), {"database"})
        self.assertTrue(graph["networks"]["database"]["internal"])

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
                self.assertEqual(app["environment"]["ENV_WEB_HOSTNAME"], target)
                self.assertEqual(app["environment"]["ENV_MCP_HOSTNAME"], "mcp.example.com")
                self.assertEqual(app["environment"]["ENV_MCP_PORT"], "8082")
                self.assertEqual({port["target"] for port in app["ports"]}, {8443})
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
            patch(
                "builtins.input",
                side_effect=lambda prompt: (
                    self.browser if "browser hostname" in prompt else "mcp.example.com"
                ),
            ),
            patch("builtins.print"),
        ):
            yield build

    browser = "day.example.com"

    def install(self, *options):
        args = cli.command_parser().parse_args(["start", *options])
        cli.guided_start(args)
        return os.environ["ENV_WEB_HOSTNAME"]

    def test_setup_asks_for_the_browser_hostname_of_a_new_connector(self):
        with self.guided_setup():
            self.assertEqual(self.install("--cloudflare"), "day.example.com")
            self.assertEqual(os.environ["ENV_MCP_HOSTNAME"], "mcp.example.com")
            self.assertEqual(cli.read(cli.HOME / "tunnel-web-hostname"), b"day.example.com")
            cli.tunnel(cli.command_parser().parse_args(["tunnel", "web", "--disable"]))
            self.assertEqual(self.install(), "")
            self.assertEqual(os.environ["ENV_MCP_HOSTNAME"], "mcp.example.com")
            with patch("builtins.input", return_value="RECREATE"):
                self.assertEqual(self.install("--recreate"), "")

    def test_setup_keeps_browser_access_local_when_no_hostname_is_given(self):
        self.browser = ""
        with self.guided_setup():
            self.assertEqual(self.install("--cloudflare"), "")
            self.assertEqual(cli.read(cli.HOME / "tunnel-web-hostname"), b"disabled")
            # The choice is saved, so an update never asks again.
            self.browser = "day.example.com"
            self.assertEqual(self.install(), "")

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

    def test_only_setup_asks_for_the_browser_hostname_of_an_existing_connector(self):
        render = cli.compose
        with self.guided_setup() as build:
            self.assertEqual(self.install(), "")
            self.assertFalse((cli.HOME / "tunnel-web-hostname").exists())
            token = synthetic_tunnel_token()
            cli.save_tunnel("mcp.example.com", token)
            cli.write(cli.HOME / "tunnel-port", "8082")
            cli.up()
            self.assertEqual(os.environ["ENV_WEB_HOSTNAME"], "")
            build.side_effect = OSError()
            with self.assertRaises(OSError):
                self.install()
            self.assertFalse((cli.HOME / "tunnel-web-hostname").exists())
            build.side_effect = None
            self.assertEqual(self.install(), "day.example.com")
            self.assertEqual(os.environ["ENV_MCP_HOSTNAME"], "mcp.example.com")
            self.assertEqual(os.environ["ENV_MCP_PORT"], "8082")
            self.assertEqual(cli.read(cli.HOME / "tunnel-token").decode(), token)
            graph = json.loads(
                render("config", "--format", "json", include_tunnel=True, capture=True)
            )
            app = graph["services"]["app"]
            self.assertEqual(app["environment"]["ENV_WEB_HOSTNAME"], "day.example.com")
            self.assertEqual(app["environment"]["ENV_MCP_HOSTNAME"], "mcp.example.com")
            self.assertEqual(app["environment"]["ENV_MCP_PORT"], "8082")
            self.assertEqual({port["target"] for port in app["ports"]}, {8443})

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

    def test_doctor_checks_anonymous_status_without_private_information(self):
        with (
            patch.object(cli.ssl, "create_default_context"),
            patch.object(cli.http.client, "HTTPSConnection") as connect,
            patch("builtins.print") as output,
        ):
            response = connect.return_value.getresponse.return_value
            response.status = 200
            for providers in ([], [{"id": "google", "name": "Google"}]):
                response.read.return_value = json.dumps(
                    {"authenticated": False, "providers": providers, "csrf": "a" * 64}
                )
                cli.wait_for_tls(self.base)
                connect.return_value.request.assert_called_with("GET", "/api/session")
                self.assertNotIn("a" * 64, str(output.call_args_list))
                self.assertEqual(
                    "Nobody can sign in yet" in str(output.call_args_list), not providers
                )
                output.reset_mock()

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
                "Mail notifications arrive at https://mcp.example.com/api/mail/push."
            )
            output.assert_any_call(
                "Text messages arrive at https://mcp.example.com/api/sms/inbound, and their delivery "
                "reports under https://mcp.example.com/api/sms/status/."
            )
            self.assertIn("https://mcp.example.com/<user ID>", str(output.call_args_list))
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
            response.getheader.return_value = (
                'Bearer realm="DayByDay", resource_metadata="https://mcp.example.com/.well-known/x"'
            )
            cli.check_tunnel("mcp.example.com")
            connect.return_value.request.assert_called_once_with(
                "POST", cli.PROBE_PATH, body=b"{}", headers={"Content-Type": "application/json"}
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
            with self.assertRaisesRegex(SystemExit, "address returned 404.*leave Path empty"):
                cli.check_tunnel("mcp.example.com")
            connect.return_value.request.side_effect = cli.socket.gaierror()
            with self.assertRaisesRegex(SystemExit, "Local DNS.*--public-dns"):
                cli.check_tunnel("mcp.example.com")

    def test_public_dns_requires_an_explicit_flag_and_checks_the_same_address(self):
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
            self.assertEqual(command[-1], "https://mcp.example.com" + cli.PROBE_PATH)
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

    def test_the_text_message_routes_are_checked_only_on_request_and_without_a_secret(self):
        parser = cli.command_parser()
        self.assertFalse(parser.parse_args(["tunnel", "check"]).sms)
        challenge = 'Bearer realm="DayByDay"'
        refusal = b'{"errorCode":"access_denied","messageError":"access_denied","data":{}}'
        form = {"Content-Type": "application/x-www-form-urlencoded"}
        with (
            patch.object(cli, "configured_tunnel", return_value="mcp.example.com"),
            patch.object(cli.http.client, "HTTPSConnection") as connect,
            patch("builtins.print") as output,
        ):
            response = connect.return_value.getresponse.return_value
            response.status = 401
            response.getheader.return_value = challenge
            response.read.return_value = refusal
            cli.tunnel(parser.parse_args(["tunnel", "check"]))
            self.assertEqual(connect.return_value.request.call_count, 1)
            args = parser.parse_args(["tunnel", "check", "--sms"])
            cli.tunnel(args)
            requests = [
                (call.args, call.kwargs) for call in connect.return_value.request.call_args_list
            ]
            self.assertEqual(
                requests[2:],
                [
                    (("POST", "/api/sms/inbound"), {"body": b"Body=", "headers": form}),
                    (
                        ("POST", "/api/sms/status/" + "0" * 32),
                        {"body": b"Body=", "headers": form},
                    ),
                ],
            )
            self.assertIn("refused a request without a signature", str(output.call_args_list))
            # Whatever else answers there is not the app, and neither is an app that accepts such a request.
            for status, body in (
                (200, b"<Response/>"),
                (302, refusal),
                (403, refusal),
                (404, b""),
                (401, b"<html>Sign in</html>"),
                (401, b"[]"),
                (401, b'{"errorCode":"other"}'),
            ):
                response.status, response.read.return_value = status, body
                with self.assertRaisesRegex(SystemExit, "/api/sms/inbound"):
                    cli.check_sms_routes("mcp.example.com")
            connect.return_value.request.side_effect = TimeoutError()
            with self.assertRaisesRegex(SystemExit, "did not respond"):
                cli.check_sms_routes("mcp.example.com")
            self.assertEqual(
                connect.return_value.close.call_count, connect.return_value.request.call_count
            )

    def test_the_text_message_routes_can_be_checked_over_public_dns(self):
        args = cli.command_parser().parse_args(["tunnel", "check", "--public-dns", "--sms"])
        refusal = b'{"errorCode":"access_denied"}\n401'
        with (
            patch.object(cli, "configured_tunnel", return_value="mcp.example.com"),
            patch.object(cli, "call") as run,
            patch("builtins.print"),
        ):
            run.side_effect = [b'401\nBearer realm="DayByDay"', refusal, refusal]
            cli.tunnel(args)
            commands = [call.args for call in run.call_args_list]
            self.assertEqual(
                [command[-1] for command in commands],
                [
                    "https://mcp.example.com" + path
                    for path in (cli.PROBE_PATH, "/api/sms/inbound", "/api/sms/status/" + "0" * 32)
                ],
            )
            for command in commands[1:]:
                self.assertEqual(command[:2], ("curl", "--disable"))
                self.assertEqual(command[command.index("--data") + 1], "Body=")
                self.assertFalse(
                    {"--insecure", "--doh-insecure", "--location", "--cookie"} & set(command)
                )
                self.assertNotIn("Authorization", " ".join(command))
            for answer in (b"\n404", b"<html></html>\n401", b"", b"401"):
                run.side_effect = [b'401\nBearer realm="DayByDay"', answer]
                with self.assertRaises(SystemExit):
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

    def test_the_application_has_no_volume_and_every_setting_is_an_environment_variable(self):
        cli.settings(self.base, "daybyday-" + "1" * 16)
        secrets = {
            "ENV_DB_APP_PASSWORD": "app-password",
            "ENV_DB_MIGRATOR_PASSWORD": "migrator-password",
            "ENV_VAULT_KEY": "vault",
            "ENV_TLS_CERT": "-----BEGIN CERTIFICATE-----\nsynthetic\n-----END CERTIFICATE-----",
            "ENV_OPENAI_API_KEY": "synthetic-openai",
            "ENV_TWILIO_ACCOUNT_SID": "synthetic-account",
            "ENV_TWILIO_API_KEY": "synthetic-key",
            "ENV_TWILIO_API_SECRET": "synthetic-secret",
            "ENV_TWILIO_SIGNING_SECRET": "synthetic-signing",
            "ENV_STORAGE_ACCESS_KEY": "access",
            "ENV_STORAGE_SECRET_KEY": "secret",
        }
        with patch.object(cli, "runtime_environment", return_value=secrets):
            graph = json.loads(
                cli.compose("--profile", "tools", "config", "--format", "json", capture=True)
            )
        services = graph["services"]
        self.assertEqual(
            set(services), {"app", "files", "migrate", "permissions", "postgres", "storage"}
        )
        for name, service in services.items():
            mounts = {volume["target"]: volume for volume in service.get("volumes", [])}
            self.assertTrue(service["image"].endswith(f":v{cli.FORMAT}"))
            if name != "app":
                self.assertFalse(service.get("ports"))
                self.assertFalse(
                    {"ENV_INSTALLATION", *cli.TWILIO_KEYS} & set(service.get("environment") or {})
                )
            if name not in ("postgres", "storage"):
                # Only the database and the object store keep data. No other service has any volume.
                self.assertEqual(mounts, {})
            if name in ("migrate", "permissions"):
                self.assertEqual(service["environment"]["PGUSER"], "migrator")
                self.assertEqual(service["environment"]["PGPASSWORD"], "migrator-password")
                self.assertEqual(set(service["networks"]), {"database"})
            if name == "postgres":
                self.assertEqual(set(mounts), {"/var/lib/postgresql"})
                self.assertEqual(set(service["networks"]), {"database"})
                self.assertFalse(service.get("ports"))
                self.assertEqual(service["environment"]["POSTGRES_APP_PASSWORD"], "app-password")
            if name == "app":
                environment = service["environment"]
                self.assertEqual(environment["ENV_MCP_HOSTNAME"], "")
                self.assertEqual(environment["ENV_WEB_HOSTNAME"], "")
                self.assertEqual(environment["PGHOST"], "postgres")
                self.assertEqual(environment["PGUSER"], "dayapp")
                self.assertEqual(environment["PGPASSWORD"], "app-password")
                self.assertEqual(environment["ENV_VAULT_KEY"], "vault")
                self.assertEqual(environment["ENV_TLS_CERT"], secrets["ENV_TLS_CERT"])
                self.assertEqual(environment["ENV_OPENAI_API_KEY"], "synthetic-openai")
                for setting in cli.TWILIO_KEYS:
                    self.assertEqual(environment[setting], secrets[setting])
                # A database that moves to another installation is recognized by this name.
                self.assertEqual(environment["ENV_INSTALLATION"], "daybyday-" + "1" * 16)
                self.assertEqual(environment["ENV_STORAGE_ENDPOINT"], "http://storage:9000")
                self.assertEqual(environment["ENV_STORAGE_ACCESS_KEY"], "access")
                self.assertEqual(environment["ENV_STORAGE_SECRET_KEY"], "secret")
                # Nothing names a person, a folder or a file, and what an admin changes in Admin is not host environment.
                for name in (
                    "ENV_OWNER_EMAIL",
                    "ENV_CONFIG",
                    "ENV_BACKUP_DIR",
                    "ENV_SIGNUP",
                    "ENV_MAX_USERS",
                    "ENV_SIGNUPS_PER_HOUR",
                    "ENV_USER_QUESTIONS",
                    "ENV_USER_TASKS",
                    "ENV_USER_EVENTS",
                    "ENV_USER_BACKUPS",
                    "ENV_MAIL_FILES",
                    "ENV_MAIL_FILES_MIB",
                    "ENV_GMAIL_TOPIC",
                    "ENV_GMAIL_SUBSCRIPTION",
                    "ENV_GMAIL_SERVICE_ACCOUNT",
                    "ENV_OAUTH",
                    "ENV_SYNC",
                    "ENV_SYNC_WEBHOOK",
                    "ENV_SYNC_POLL_MINUTES",
                    "ENV_SYNC_PARALLEL",
                    "ENV_SMS_MODE",
                    "ENV_SMS_VERIFY_SERVICE",
                    "ENV_SMS_BUDGET",
                ):
                    self.assertNotIn(name, environment)
                self.assertEqual(set(service["networks"]), {"web", "storage", "database"})
                self.assertIn("storage", service["depends_on"])
                self.assertEqual({port["target"] for port in service["ports"]}, {8443})
            if name == "storage":
                # The store has no port, no way out and no capabilities. Its keys are environment variables.
                self.assertFalse(service.get("ports"))
                self.assertEqual(set(service["networks"]), {"storage"})
                self.assertTrue(service["read_only"])
                self.assertEqual(service["cap_drop"], ["ALL"])
                self.assertEqual(set(mounts), {"/data"})
                self.assertEqual(mounts["/data"]["source"], str(self.base / "storage"))
                self.assertFalse(mounts["/data"].get("read_only"))
                self.assertEqual(service["environment"]["MINIO_ROOT_USER"], "access")
            if name == "files":
                self.assertEqual(set(service["networks"]), {"storage"})
        self.assertTrue(graph["networks"]["storage"]["internal"])
        self.assertTrue(graph["networks"]["database"]["internal"])

    def test_up_generates_the_database_passwords_and_vault_key_once(self):
        self.app()
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "migrate"),
            patch.object(cli, "check_mounts"),
            patch.object(cli, "compose"),
            patch.object(cli, "wait_for_tls"),
        ):
            cli.up()
            first = {
                name: cli.read(self.base / "app" / name)
                for name in ("database-app-password", "database-migrator-password", "vault-key")
            }
            cli.up()
        self.assertRegex(first["database-app-password"].decode(), "^[0-9a-f]{48}$")
        self.assertNotEqual(first["database-app-password"], first["database-migrator-password"])
        self.assertEqual(len(base64.b64decode(first["vault-key"], validate=True)), 32)
        for name, value in first.items():
            self.assertEqual(cli.read(self.base / "app" / name), value)

    def test_up_provisions_the_object_store_once(self):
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
            access = cli.read(self.base / "app/storage-access-key")
            secret = cli.read(self.base / "app/storage-secret-key")
            self.assertRegex(access.decode(), "^[0-9a-f]{20}$")
            self.assertRegex(secret.decode(), "^[0-9a-f]{40}$")
            cli.write(folder / "saved", "synthetic")
            cli.up()
            # Keys and data survive a second start.
            self.assertEqual(cli.read(self.base / "app/storage-access-key"), access)
            self.assertEqual(cli.read(self.base / "app/storage-secret-key"), secret)
            self.assertEqual(cli.read(folder / "saved"), b"synthetic")
            self.assertFalse(any("--import-files" in c.args for c in compose.call_args_list))
            self.assertFalse((self.base / "exports").exists())

    def test_runtime_environment_reads_private_files_and_day_env(self):
        self.app()
        with patch.object(cli, "HOME", self.base):
            cli.write(self.base / "app/tls.crt", "-----BEGIN CERTIFICATE-----\nsynthetic\n")
            cli.write(self.base / "app/vault-key", "vault\n")
            self.assertEqual(
                cli.runtime_environment(self.base),
                {
                    "ENV_TLS_CERT": "-----BEGIN CERTIFICATE-----\nsynthetic",
                    "ENV_VAULT_KEY": "vault",
                },
            )
            cli.write(
                self.base / "day.env",
                "# A comment\nENV_OPENAI_API_KEY='synthetic-key'\n\nENV_OPENAI_MODEL=synthetic-model\n",
            )
            environment = cli.runtime_environment(self.base)
            self.assertEqual(environment["ENV_OPENAI_API_KEY"], "synthetic-key")
            self.assertEqual(environment["ENV_OPENAI_MODEL"], "synthetic-model")
            # A name that is not a documented setting, a repeat and a loose line stop the start.
            for invalid in (
                "ENV_UNKNOWN=1\n",
                "ENV_OPENAI_MODEL=a\nENV_OPENAI_MODEL=b\n",
                "not a setting\n",
                "ENV_OPENAI_MODEL=a\x07b\n",
            ):
                cli.replace_private(self.base / "day.env", invalid)
                with self.assertRaises(SystemExit):
                    cli.read_operator_settings(self.base)
            # A file other accounts can read is refused, like every other private file.
            (self.base / "day.env").chmod(0o644)
            with self.assertRaises(SystemExit):
                cli.read_operator_settings(self.base)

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
        client_path = self.base / "download.json"
        client = {
            "client_id": "synthetic-app.apps.googleusercontent.com",
            "client_secret": "synthetic",
            "redirect_uris": ["https://localhost:7443/api/session/google/callback"],
        }
        with patch.object(cli, "HOME", self.base), patch("builtins.print") as output:
            for invalid in (
                {"installed": client},
                {"web": {**client, "redirect_uris": []}},
                {"web": {**client, "client_secret": ""}},
                None,
            ):
                client_path.write_text(json.dumps(invalid))
                with self.assertRaises(SystemExit):
                    cli.configure_google(client_path)
                self.assertFalse((self.base / "day.env").exists())
            client_path.write_text(json.dumps({"web": client}))
            cli.configure_google(client_path)
            self.assertNotIn("synthetic", str(output.call_args_list))
            settings = cli.read_operator_settings(self.base)
            self.assertEqual(settings["ENV_GOOGLE_CLIENT_ID"], client["client_id"])
            self.assertEqual(settings["ENV_GOOGLE_CLIENT_SECRET"], "synthetic")
            self.assertEqual((self.base / "day.env").stat().st_mode & 0o777, 0o600)
            # The browser route must be registered too, and the other settings stay.
            cli.write_operator_settings(
                self.base, {**settings, "ENV_OPENAI_MODEL": "synthetic-model"}
            )
            cli.write(self.base / "tunnel-web-hostname", "web.example.com")
            with self.assertRaisesRegex(SystemExit, "https://web.example.com"):
                cli.configure_google(client_path)
            client["redirect_uris"].append("https://web.example.com/api/session/google/callback")
            client_path.write_text(json.dumps({"web": client}))
            cli.configure_google(client_path)
            self.assertEqual(
                cli.read_operator_settings(self.base)["ENV_OPENAI_MODEL"], "synthetic-model"
            )

    def test_openai_settings_ask_for_the_key_at_a_hidden_prompt(self):
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli.sys.stdin, "isatty", return_value=True),
            patch.object(cli.sys.stdout, "isatty", return_value=True),
            patch.object(cli, "read_hidden", return_value="sk-" + "a" * 40),
            patch("builtins.print") as output,
        ):
            cli.configure_openai("synthetic-model", "low")
            settings = cli.read_operator_settings(self.base)
            self.assertEqual(settings["ENV_OPENAI_API_KEY"], "sk-" + "a" * 40)
            self.assertEqual(settings["ENV_OPENAI_MODEL"], "synthetic-model")
            self.assertEqual(settings["ENV_OPENAI_REASONING"], "low")
            self.assertNotIn("sk-", str(output.call_args_list))
            cli.configure_openai("other-model", None)
            settings = cli.read_operator_settings(self.base)
            self.assertEqual(settings["ENV_OPENAI_MODEL"], "other-model")
            self.assertNotIn("ENV_OPENAI_REASONING", settings)
            with self.assertRaises(SystemExit):
                cli.configure_openai("bad model!", None)
            with patch.object(cli, "read_hidden", return_value="not a key"):
                with self.assertRaises(SystemExit):
                    cli.configure_openai("synthetic-model", None)

    def test_twilio_access_is_typed_and_its_secrets_are_hidden(self):
        account, key = "AC" + "0" * 32, "SK" + "1" * 32
        secret, signing = "s" * 32, "2" * 32
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli.sys.stdin, "isatty", return_value=True) as tty,
            patch.object(cli.sys.stdout, "isatty", return_value=True),
            patch("builtins.input", side_effect=[f" {account} ", key]) as typed,
            patch.object(cli, "read_hidden", side_effect=[secret, signing]) as hidden,
            patch("builtins.print") as output,
        ):
            cli.write_operator_settings(self.base, {"ENV_OPENAI_MODEL": "synthetic-model"})
            cli.configure_twilio()
            saved = {
                "ENV_OPENAI_MODEL": "synthetic-model",
                "ENV_TWILIO_ACCOUNT_SID": account,
                "ENV_TWILIO_API_KEY": key,
                "ENV_TWILIO_API_SECRET": secret,
                "ENV_TWILIO_SIGNING_SECRET": signing,
            }
            self.assertEqual(cli.read_operator_settings(self.base), saved)
            self.assertEqual((typed.call_count, hidden.call_count), (2, 2))
            for value in (secret, signing):
                self.assertNotIn(value, str(output.call_args_list))
            # A wrong value, such as a secret at the wrong prompt, saves nothing and is not repeated.
            for answers, secrets in (
                (["SK" + "0" * 32], []),
                ([account, "AC" + "1" * 32], []),
                ([account, key], ["too short", signing]),
                ([account, key], [secret, "two words " * 4]),
            ):
                typed.side_effect, hidden.side_effect = answers, secrets
                with self.assertRaises(SystemExit) as refused:
                    cli.configure_twilio()
                for value in (*answers, *secrets):
                    self.assertNotIn(value, str(refused.exception))
            self.assertEqual(cli.read_operator_settings(self.base), saved)
            tty.return_value = False
            with self.assertRaisesRegex(SystemExit, "interactive"):
                cli.configure_twilio()
            cli.remove_twilio()
            self.assertEqual(
                cli.read_operator_settings(self.base), {"ENV_OPENAI_MODEL": "synthetic-model"}
            )

    def test_removing_twilio_access_that_was_never_saved_writes_no_file(self):
        with patch.object(cli, "HOME", self.base), patch("builtins.print"):
            cli.remove_twilio()
        self.assertEqual(list(self.base.iterdir()), [])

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

    def test_older_installations_are_never_upgraded_in_place(self):
        for conf in ({}, {"format": cli.FORMAT - 1}):
            with self.assertRaisesRegex(SystemExit, "--recreate"):
                cli.require_current({**conf, "project": "daybyday-" + "0" * 16})
        cli.require_current({"format": cli.FORMAT, "project": "daybyday-" + "0" * 16})

    def test_settings_of_another_release_are_never_copied(self):
        with patch.object(cli, "issue"):
            for number, kept in ((cli.FORMAT, True), (cli.FORMAT - 1, False)):
                previous = self.base / f"previous-{number}"
                cli.create_installation(previous)
                cli.replace_private(previous / "config.json", json.dumps({"format": number}))
                cli.write(previous / "day.env", "ENV_OPENAI_MODEL=synthetic-model\n")
                cli.create_installation(self.base / f"next-{number}", previous)
                self.assertEqual((self.base / f"next-{number}" / "day.env").exists(), kept)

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
            cli.create_installation(home)
            conf = cli.load()
            cli.save_tunnel("mcp.example.com", synthetic_tunnel_token())
            cli.write(home / "tunnel-web-hostname", "day.example.com")
            cli.write(home / "app/obsolete", "synthetic")
            cli.write(home / "day.env", "ENV_OPENAI_MODEL=synthetic-model\n")
            cli.write(home / "storage/saved", "synthetic")
            args = cli.command_parser().parse_args(["start", "--recreate"])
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
            self.assertEqual(list((home / "storage").iterdir()), [])
            self.assertEqual(cli.read(old / "storage/saved"), b"synthetic")
            # The new installation has an object store, a database and a vault of its own, with secrets the old one
            # never had. The settings in day.env stay.
            for secret in (
                "storage-secret-key",
                "database-app-password",
                "database-migrator-password",
                "vault-key",
            ):
                self.assertNotEqual(cli.read(home / "app" / secret), cli.read(old / "app" / secret))
            self.assertEqual(cli.read(home / "day.env"), cli.read(old / "day.env"))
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
            patch("builtins.print") as shown,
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
            # The export holds encrypted text, and the key that opens it is a file of its own.
            self.assertIn("Keep a copy of app/vault-key", str(shown.call_args_list))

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
                cli.restore(dump, store)
            store.chmod(0o600)
            cli.restore(dump, store)
            imports = [c for c in calls if "--import-store" in c[0]]
            self.assertEqual(len(imports), 1)
            self.assertEqual(imports[0][1]["stdin"].name, str(store))
            self.assertTrue((home / "storage").is_dir())
            self.assertNotIn("not restored", str(output.call_args_list))
            # The new installation has a key of its own, which opens nothing of the export.
            self.assertIn("replace app/vault-key", str(output.call_args_list))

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
            cli.restore(dump)
            self.assertFalse(any("--import-store" in c.args for c in compose.call_args_list))
            self.assertIn("attachments and backups were not restored", str(output.call_args_list))


if __name__ == "__main__":
    unittest.main()
