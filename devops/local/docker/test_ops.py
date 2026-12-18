"""Synthetic checks. No real accounts, home directory, Docker daemon or PostgreSQL."""

import argparse
import base64
import datetime as dt
import json
import os
import sys
import tempfile
import unittest
import uuid
from pathlib import Path
from unittest.mock import Mock, call, patch

import backup
import cli
import recovery_kit

KIT_PHRASE = "Synthetic kit phrase 123"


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

    def test_setup_and_promotion_accept_local_kits_without_media_prompt(self):
        home = self.base / "state"
        copies = self.base / "copies"
        kit = self.base / "my keys" / "kit"
        new_kit = self.base / "recovered" / "kit"
        identifier = uuid.uuid4()
        os.environ["TMPDIR"] = str(self.base)
        call = cli.call

        def without_docker(program, *args, **options):
            if program == "docker":
                return b""
            return call(program, *args, **options)

        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load", return_value={"backups": str(copies)}),
            patch.object(cli, "docker_ready"),
            patch.object(cli, "call", side_effect=without_docker),
            patch.object(cli, "generate_identity", return_value=(b"synthetic", b"recipient")),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch("builtins.print") as output,
            patch("builtins.input", side_effect=[str(identifier)]) as prompt,
            patch.object(
                cli.getpass,
                "getpass",
                side_effect=[
                    KIT_PHRASE,
                    KIT_PHRASE,
                    KIT_PHRASE,
                    "synthetic vault phrase",
                    "synthetic vault phrase",
                    "new synthetic kit phrase",
                    "new synthetic kit phrase",
                ],
            ) as phrase,
        ):
            cli.setup(argparse.Namespace(kit=kit, backups=copies, hours=6))
            prompt.assert_not_called()
            self.assertEqual(phrase.call_count, 2)
            self.assertNotIn(str(kit), (home / "config.json").read_text())
            moved = kit.rename(self.base / "moved kit")
            moved.chmod(0o755)
            (moved / recovery_kit.NAME).chmod(0o644)
            new_kit.mkdir(parents=True)
            new_kit.chmod(0o755)
            for extension in ("age", "json"):
                (copies / f"{identifier}.{extension}").touch()
            promotion = argparse.Namespace(
                id=identifier,
                source=copies,
                kit=moved,
                promote=True,
                dry_run=False,
                new_home=self.base / "new state",
                new_kit=new_kit,
                backups=self.base / "new copies",
            )
            (moved / recovery_kit.NAME).rename(moved / "missing")
            with self.assertRaisesRegex(SystemExit, "recovery.dby"):
                cli.recovery(promotion)
            prompt.assert_not_called()
            self.assertEqual(phrase.call_count, 2)
            (moved / "missing").rename(moved / recovery_kit.NAME)
            cli.recovery(promotion)
            prompt.assert_called_once()
            self.assertIn("backup ID", prompt.call_args.args[0])
            self.assertIn(str(identifier), str(output.call_args_list))
            self.assertIn("16 to 256", str(output.call_args_list))
            self.assertEqual(phrase.call_count, 7)
            self.assertIn("new vault passphrase", phrase.call_args_list[3].args[0])
            self.assertIn("new kit passphrase", phrase.call_args_list[-1].args[0])
            for question in phrase.call_args_list:
                self.assertIn("hidden", question.args[0])
            for secret in (KIT_PHRASE, "synthetic vault phrase", "new synthetic kit phrase"):
                self.assertNotIn(secret, str(output.call_args_list))
        original = recovery_kit.decrypt((moved / recovery_kit.NAME).read_bytes(), KIT_PHRASE)
        restored = recovery_kit.decrypt(
            (new_kit / recovery_kit.NAME).read_bytes(), "new synthetic kit phrase"
        )
        self.assertEqual(restored.key, original.key)
        self.assertEqual(restored.identity, b"synthetic")
        self.assertNotEqual(restored.public, original.public)

    def test_new_kit_does_not_overwrite_existing_files(self):
        kit = self.base / "kit"
        kit.mkdir()
        cli.write(kit / "key", "existing")
        with self.assertRaises(SystemExit):
            cli.prepare(self.base / "state", self.base / "copies", kit, 6)
        self.assertEqual(cli.read(kit / "key"), b"existing")
        self.assertEqual(list(self.base.iterdir()), [kit])

    def test_encrypt_legacy_kit_preserves_keys_and_exports_only_public_files(self):
        source, target, public = (self.base / name for name in ("old", "USB kit", "verification"))
        source.mkdir()
        source.chmod(0o755)
        material = recovery_kit.Material(
            os.urandom(32), b"synthetic private identity", b"synthetic public key"
        )
        files = {
            "key": material.key,
            "identity": material.identity,
            "verify.pem": material.public,
            "verify.sha256": material.fingerprint.encode(),
        }
        for name, data in files.items():
            (source / name).write_bytes(data)
            (source / name).chmod(0o644)
        with (
            patch.object(cli, "HOME", self.base / "no installation"),
            patch.object(cli, "read_hidden", return_value=KIT_PHRASE),
            patch.object(cli, "call") as external,
            patch("builtins.print") as output,
        ):
            with patch.object(
                sys,
                "argv",
                ["daybyday", "encrypt-kit", "--kit", str(source), "--new-kit", str(target)],
            ):
                cli.main()
                with self.assertRaisesRegex(SystemExit, "empty"):
                    cli.main()
            self.assertEqual({item.name: item.read_bytes() for item in source.iterdir()}, files)
            self.assertEqual(list(target.iterdir()), [target / recovery_kit.NAME])
            bundle = (target / recovery_kit.NAME).read_bytes()
            for value in (*files.values(), material.recovery, KIT_PHRASE.encode()):
                self.assertNotIn(value, bundle)
            target.chmod(0o755)
            (target / recovery_kit.NAME).chmod(0o444)
            with patch.object(os, "getuid", return_value=os.getuid() + 1):
                self.assertEqual(cli.open_kit(target), material)
            with patch.object(
                sys,
                "argv",
                ["daybyday", "export-verification", "--kit", str(target), "--out", str(public)],
            ):
                cli.main()
            self.assertEqual(
                {item.name: item.read_bytes() for item in public.iterdir()},
                {name: value for name, value in files.items() if name.startswith("verify.")},
            )
            external.assert_not_called()
            for secret in (material.key.decode(), material.identity.decode(), KIT_PHRASE):
                self.assertNotIn(secret, str(output.call_args_list))

    def test_kit_rejects_wrong_passphrase_tampering_and_downgrade_to_loose_key(self):
        home, kit, digest = self.setup_code_fixture()
        material = recovery_kit.Material(b"k" * 32, b"test identity", b"public")
        bundle = kit / recovery_kit.NAME
        encrypted = recovery_kit.encrypt(material, KIT_PHRASE)
        self.assertNotEqual(encrypted, recovery_kit.encrypt(material, KIT_PHRASE))
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "require_uninitialized") as session,
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch("builtins.print") as output,
            patch("builtins.input") as prompt,
        ):
            for data, phrase in (
                (encrypted, "incorrect synthetic passphrase"),
                (encrypted[:-1] + bytes([encrypted[-1] ^ 1]), KIT_PHRASE),
                (encrypted[:30], KIT_PHRASE),
                (b"X" + encrypted[1:], KIT_PHRASE),
            ):
                bundle.write_bytes(data)
                with (
                    patch.object(cli, "read_hidden", return_value=phrase),
                    self.assertRaisesRegex(SystemExit, "unchanged"),
                ):
                    cli.offer_setup_code(kit)
            self.assertEqual(cli.read(digest).decode(), cli.sha(b"previous"))
            session.assert_not_called()
            prompt.assert_not_called()
            self.assertNotIn(material.key.decode(), str(output.call_args_list))

    def test_kit_rejects_links_pipes_and_excessive_input_before_prompt(self):
        kit = self.base / "usb"
        kit.mkdir()
        bundle = kit / recovery_kit.NAME
        with patch.object(cli, "read_hidden") as prompt:
            bundle.symlink_to(self.base / "missing")
            with self.assertRaises(SystemExit):
                cli.open_kit(kit)
            bundle.unlink()
            os.mkfifo(bundle)
            with self.assertRaises(SystemExit):
                cli.open_kit(kit)
            bundle.unlink()
            bundle.write_bytes(b"x" * (recovery_kit.MAX_SIZE + 1))
            with self.assertRaises(SystemExit):
                cli.open_kit(kit)
            prompt.assert_not_called()

    def test_show_key_requires_terminal_and_reveals_only_the_verified_key(self):
        home, kit, _ = self.setup_code_fixture()
        material = recovery_kit.Material(b"k" * 32, b"private identity", b"public")
        (kit / recovery_kit.NAME).write_bytes(recovery_kit.encrypt(material, KIT_PHRASE))
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load"),
            patch("builtins.print") as output,
            patch.object(sys, "argv", ["daybyday", "show-key", "--kit", str(kit)]),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=False) as tty,
            patch.object(cli, "read_hidden", return_value=KIT_PHRASE) as prompt,
        ):
            with self.assertRaisesRegex(SystemExit, "interactive"):
                cli.main()
            prompt.assert_not_called()
            tty.return_value = True
            cli.main()
            self.assertEqual(output.call_args.args, (material.key.decode(),))
            self.assertNotIn(material.identity.decode(), str(output.call_args_list))
            self.assertNotIn(KIT_PHRASE, str(output.call_args_list))

    def test_invalid_kit_phrase_and_failed_usb_write_leave_activation_unchanged(self):
        home, conf = self.new_kit_fixture()
        target = self.base / "usb"
        before = {p: cli.read(p) for p in home.rglob("*") if p.is_file()}
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "require_uninitialized"),
            patch.object(cli, "generate_identity", return_value=(b"fixture", b"recipient")),
            patch.object(cli, "compose") as compose,
            patch("builtins.print"),
        ):
            for phrases in (["short"], ["x" * 20], [KIT_PHRASE, "mismatch"]):
                with (
                    patch.object(cli, "read_hidden", side_effect=phrases),
                    self.assertRaises(SystemExit),
                ):
                    cli.activate_new_kit(target, conf)
            self.assertFalse(target.exists())
            with (
                patch.object(cli, "read_hidden", return_value=KIT_PHRASE),
                patch.object(os, "fsync", side_effect=OSError()),
                self.assertRaisesRegex(SystemExit, "write the kit"),
            ):
                cli.activate_new_kit(target, conf)
            self.assertFalse(any(target.iterdir()))
            self.assertEqual({p: cli.read(p) for p in home.rglob("*") if p.is_file()}, before)
            compose.assert_not_called()

    def test_only_empty_private_destinations_get_automatic_permissions(self):
        for name in ("config", "backup", "usb", "used"):
            (self.base / name).mkdir()
            (self.base / name).chmod(0o755)
        (self.base / "used" / "existing").touch()
        with self.assertRaises(SystemExit):
            cli.make_dir(self.base / "used")
        with patch.object(cli, "read_hidden") as prompt, patch("builtins.print"):
            cli.prepare(self.base / "config", self.base / "backup", self.base / "usb", 6, dry=True)
            prompt.assert_not_called()
        for name in ("config", "backup", "usb", "used"):
            expected = 0o700 if name in ("config", "backup") else 0o755
            self.assertEqual((self.base / name).stat().st_mode & 0o777, expected)

    def test_restore_sends_only_identity_and_public_key_on_stdin(self):
        material = recovery_kit.Material(os.urandom(32), b"private identity", b"signer")
        with patch.object(cli, "compose") as compose:
            cli.restore_backup(str(uuid.uuid4()), material)
        args = compose.call_args.args
        self.assertNotIn(material.identity.decode(), str(args))
        self.assertNotIn(material.key.decode(), str(args))
        payload = compose.call_args.kwargs["data"]
        self.assertEqual(
            [base64.b64decode(line) for line in payload.splitlines()],
            [material.identity, material.public],
        )

    def setup_code_fixture(self):
        home = self.base / "installation"
        kit = self.base / "moved kit"
        (home / "app").mkdir(parents=True)
        kit.mkdir()
        cli.write(home / "config.json", "{}")
        cli.write(kit / "key", base64.b64encode(b"k" * 32))
        cli.write(home / "app/recovery.sha256", cli.sha(b"k" * 32))
        digest = home / "app/bootstrap.sha256"
        cli.write(digest, cli.sha(b"previous"))
        return home, kit, digest

    def new_kit_fixture(self):
        home, _, _ = self.setup_code_fixture()
        (home / "backup").mkdir()
        for directory in ("app", "backup"):
            cli.write(home / directory / "verify.pem", b"public")
        cli.write(home / "backup/recipient", b"previous recipient")
        conf = dict(
            backups=str(self.base / "backups"),
            project="daybyday-" + "0" * 16,
            hours=6,
            recipient=cli.sha(b"previous recipient"),
        )
        (home / "config.json").write_text(json.dumps(conf))
        return home, conf

    def test_new_kit_command_does_not_need_the_previous_kit(self):
        home, conf = self.new_kit_fixture()
        new = self.base / "new kit"
        new.mkdir()
        new.chmod(0o755)
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load", return_value=conf),
            patch.object(cli, "read_hidden", return_value=KIT_PHRASE),
            patch.object(os, "link", side_effect=OSError()),
            patch.object(os, "fchmod", side_effect=OSError()),
            patch.object(sys, "argv", ["daybyday", "setup-code", "--new-kit", str(new)]),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch.object(cli, "local_docker"),
            patch.object(cli, "running_services", return_value={"app", "backup", "postgres"}),
            patch.object(
                cli, "generate_identity", return_value=(b"new identity", b"new recipient")
            ),
            patch.object(cli, "require_uninitialized"),
            patch.object(cli, "wait_for_tls", return_value=False),
            patch.object(cli, "compose") as compose,
            patch("builtins.print") as output,
            patch("builtins.input", return_value="y") as prompt,
        ):
            cli.main()
            prompt.assert_called_once()
            self.assertIn("Generate a new recovery kit", prompt.call_args.args[0])
            self.assertEqual(compose.call_args_list[0], call("restart", "--no-deps", "app"))
            self.assertIn("backup", compose.call_args.args)
            self.assertEqual(list(new.iterdir()), [new / recovery_kit.NAME])
            material = cli.open_kit(new)
            self.assertEqual(material.identity, b"new identity")
            self.assertEqual(material.public, b"public")
            cli.check_recovery_key(new)
            self.assertEqual(cli.read(home / "backup/recipient"), b"new recipient")
            self.assertEqual(
                json.loads(cli.read(home / "config.json")),
                {**conf, "recipient": cli.sha(b"new recipient")},
            )
            self.assertEqual(os.environ["DAY_RECIPIENT_ID"], cli.sha(b"new recipient"))
            self.assertNotIn("new identity", str(output.call_args_list))
            self.assertNotIn(material.key.decode(), str(output.call_args_list))
            self.assertIn("show-key --kit", str(output.call_args_list))
            self.assertNotIn(str(new), (home / "config.json").read_text())

    def test_new_kit_decline_and_unsafe_locations_do_not_change_files(self):
        home, conf = self.new_kit_fixture()
        new = self.base / "new"
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load", return_value=conf),
            patch("builtins.print"),
            patch("builtins.input", return_value="") as prompt,
            patch.object(cli, "local_docker") as docker,
        ):
            for target in (home / "kit", Path(conf["backups"]) / "kit", self.base / "moved kit"):
                with self.subTest(target=target), self.assertRaises(SystemExit):
                    cli.offer_new_kit(target)
            prompt.assert_not_called()
            cli.offer_new_kit(new)
            self.assertFalse(new.exists())
            docker.assert_not_called()
            self.assertEqual(cli.read(home / "app/bootstrap.sha256").decode(), cli.sha(b"previous"))

    def test_inflight_registration_and_worker_failure_roll_back_new_kit(self):
        home, conf = self.new_kit_fixture()
        new = self.base / "new"
        before = {p: cli.read(p) for p in home.rglob("*") if p.is_file()}
        for registered in (True, False):
            with (
                self.subTest(registered=registered),
                patch.object(cli, "HOME", home),
                patch.object(cli, "read_hidden", return_value=KIT_PHRASE),
                patch("builtins.print"),
                patch.object(
                    cli, "generate_identity", return_value=(b"new identity", b"new recipient")
                ),
                patch.object(cli, "compose"),
                patch.object(cli, "require_uninitialized"),
                patch.object(cli, "wait_for_tls", return_value=registered),
                patch.object(
                    cli, "refresh_backup_worker", side_effect=[OSError(), None]
                ) as refresh,
            ):
                with self.assertRaises(SystemExit if registered else OSError):
                    cli.activate_new_kit(new, conf)
                self.assertEqual({p: cli.read(p) for p in home.rglob("*") if p.is_file()}, before)
                self.assertFalse(any(new.iterdir()))
                if registered:
                    refresh.assert_not_called()
                else:
                    self.assertEqual(refresh.call_count, 2)
                    refresh.assert_called_with(conf)

    def test_guided_setup_reissues_only_for_an_unfinished_repeat_installation(self):
        home, kit, digest = self.setup_code_fixture()
        running = {"app", "postgres", "backup"}
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "running_services", return_value=running),
            patch.object(cli, "require_uninitialized") as recheck,
            patch("builtins.print") as output,
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch("builtins.input", side_effect=["", "1", str(kit), "y"]) as prompt,
        ):
            cli.show_launch_result(True, existing=True)
            cli.show_launch_result(False, existing=False)
            prompt.assert_not_called()
            cli.show_launch_result(False, existing=True)
            self.assertEqual(cli.read(digest).decode(), cli.sha(b"previous"))
            recheck.assert_not_called()
            cli.show_launch_result(False, existing=True)
            recheck.assert_called_once()
            self.assertEqual(prompt.call_count, 4)
            self.assertIn("Recovery kit folder (existing)", prompt.call_args_list[2].args[0])
            self.assertIn("Generate a replacement setup code?", prompt.call_args_list[3].args[0])
            codes = [
                str(item.args[0]) for item in output.call_args_list if len(str(item.args[0])) == 64
            ]
            self.assertEqual(len(codes), 1)
            self.assertRegex(codes[0], r"^[0-9a-f]{64}$")
            self.assertEqual(cli.read(digest).decode(), cli.sha(codes[0].encode()))
            self.assertNotIn(cli.read(kit / "key").decode(), str(output.call_args_list))
            self.assertFalse(
                any(codes[0].encode() in p.read_bytes() for p in home.rglob("*") if p.is_file())
            )

    def test_check_key_is_offline_and_rejects_missing_mismatched_and_unsafe_files(self):
        home, kit, digest = self.setup_code_fixture()
        key = kit / "key"
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load"),
            patch("builtins.print") as output,
            patch.object(sys, "argv", ["daybyday", "check-key", "--kit", str(kit)]),
            patch.object(cli, "local_docker") as docker,
            patch.object(cli, "session_initialized") as session,
        ):
            cli.main()
            self.assertIn("Verified", str(output.call_args_list))
            self.assertNotIn(cli.read(key).decode(), str(output.call_args_list))
            key.write_bytes(base64.b64encode(b"x" * 32))
            with self.assertRaisesRegex(SystemExit, "does not match"):
                cli.main()
            key.write_bytes(b"invalid!")
            with self.assertRaisesRegex(SystemExit, "Invalid recovery key"):
                cli.main()
            key.write_bytes(base64.b64encode(b"k" * 32))
            kit.chmod(0o755)
            key.chmod(0o644)
            cli.main()
            with self.assertRaisesRegex(SystemExit, "private file"):
                cli.read(key)
            key.rename(kit / "other")
            with self.assertRaisesRegex(SystemExit, "no recovery.dby"):
                cli.main()
            key.symlink_to(kit / "other")
            with self.assertRaisesRegex(SystemExit, "invalid recovery kit file"):
                cli.main()
            docker.assert_not_called()
            session.assert_not_called()
            self.assertEqual(cli.read(digest).decode(), cli.sha(b"previous"))

    def test_setup_code_requires_trusted_uninitialized_host_before_and_after_confirmation(self):
        home, kit, digest = self.setup_code_fixture()
        original = cli.read(digest)
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load"),
            patch("builtins.print") as output,
            patch.object(sys, "argv", ["daybyday", "setup-code", "--kit", str(kit)]),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch("builtins.input", return_value="y") as prompt,
            patch.object(cli.ssl, "create_default_context") as tls,
            patch.object(cli, "session_initialized") as state,
        ):
            for result in (True, None, cli.ssl.SSLCertVerificationError(), ValueError()):
                state.side_effect = [result]
                with self.subTest(result=result), self.assertRaises(SystemExit):
                    cli.main()
            prompt.assert_not_called()
            for result in (True, OSError()):
                state.side_effect = [False, result]
                with self.subTest(result=result), self.assertRaises(SystemExit):
                    cli.main()
            self.assertEqual(cli.read(digest), original)
            self.assertNotIn("shown once", str(output.call_args_list))
            state.side_effect = [False, False]
            cli.main()
            tls.assert_called_with(cafile=str(home / "app/ca.crt"))
            self.assertNotEqual(cli.read(digest), original)
            self.assertIn("shown once", str(output.call_args_list))

    def test_setup_code_can_display_both_fields_with_one_unlock_only_after_confirmation(self):
        home, kit, digest = self.setup_code_fixture()
        (kit / "key").unlink()
        material = recovery_kit.Material(b"k" * 32, b"hidden identity", b"public")
        bundle = kit / recovery_kit.NAME
        encrypted = recovery_kit.encrypt(material, KIT_PHRASE)
        bundle.write_bytes(encrypted)
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load"),
            patch("builtins.print") as output,
            patch.object(sys, "argv", ["daybyday", "setup-code", "--kit", str(kit), "--show-key"]),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch.object(cli, "require_uninitialized") as guard,
            patch("builtins.input", side_effect=["n", "y", "y"]),
            patch.object(cli, "read_hidden", return_value=KIT_PHRASE) as unlock,
        ):
            cli.main()
            self.assertNotIn(material.key.decode(), str(output.call_args_list))
            guard.side_effect = [None, SystemExit("vault already exists")]
            with self.assertRaisesRegex(SystemExit, "vault already exists"):
                cli.main()
            self.assertEqual(cli.read(digest).decode(), cli.sha(b"previous"))
            self.assertNotIn(material.key.decode(), str(output.call_args_list))
            guard.side_effect = None
            unlock.reset_mock()
            output.reset_mock()
            cli.main()
            unlock.assert_called_once()
            lines = [item.args[0] for item in output.call_args_list]
            code = lines[lines.index("Setup code (64 characters, shown once)") + 1]
            self.assertEqual(cli.read(digest).decode(), cli.sha(code.encode()))
            self.assertEqual(lines.count(material.key.decode()), 1)
            self.assertTrue(any(line.startswith("Repeat passphrase") for line in lines))
            self.assertEqual(bundle.read_bytes(), encrypted)
            for value in (material.identity.decode(), KIT_PHRASE, "show-key --kit"):
                self.assertNotIn(value, str(output.call_args_list))

    def test_setup_code_show_key_uses_new_kit_only_after_activation(self):
        home, conf = self.new_kit_fixture()
        target = self.base / "fresh kit"
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load", return_value=conf),
            patch.object(
                sys, "argv", ["daybyday", "setup-code", "--new-kit", str(target), "--show-key"]
            ),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch.object(cli, "local_docker"),
            patch.object(cli, "running_services", return_value={"app", "backup", "postgres"}),
            patch.object(
                cli, "generate_identity", return_value=(b"new identity", b"new recipient")
            ),
            patch.object(cli, "require_uninitialized"),
            patch.object(cli, "wait_for_tls", return_value=False),
            patch.object(cli, "compose"),
            patch("builtins.print") as output,
            patch("builtins.input", return_value="y"),
            patch.object(cli, "read_hidden", side_effect=[KIT_PHRASE, KIT_PHRASE]),
        ):
            cli.main()
            material = recovery_kit.decrypt((target / recovery_kit.NAME).read_bytes(), KIT_PHRASE)
            self.assertEqual(output.call_args_list.count(call(material.key.decode())), 1)
            self.assertNotIn("new identity", str(output.call_args_list))
            self.assertNotIn(KIT_PHRASE, str(output.call_args_list))

    def test_setup_code_refuses_redirects_and_preserves_original_on_failure(self):
        home, kit, digest = self.setup_code_fixture()
        original = cli.read(digest)
        with (
            patch.object(cli, "HOME", home),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=False) as tty,
            patch("builtins.print") as output,
            patch.object(cli, "require_uninitialized"),
            patch("builtins.input", return_value="y") as prompt,
        ):
            with self.assertRaisesRegex(SystemExit, "interactive"):
                cli.offer_setup_code(kit)
            with self.assertRaisesRegex(SystemExit, "interactive"):
                cli.offer_setup_code(kit, show_key=True)
            prompt.assert_not_called()
            tty.return_value = True
            with patch.object(Path, "replace", side_effect=OSError()), self.assertRaises(OSError):
                cli.offer_setup_code(kit)
            with self.assertRaisesRegex(SystemExit, "folder not found"):
                cli.offer_setup_code(self.base / "missing")
            self.assertEqual(cli.read(digest), original)
            self.assertNotIn("shown once", str(output.call_args_list))
            self.assertEqual(set(home.iterdir()), {home / "config.json", home / "app"})

    def test_explicit_kit_errors_are_actionable_before_confirmation(self):
        home, kit, digest = self.setup_code_fixture()
        empty = self.base / "empty"
        empty.mkdir()
        original = cli.read(digest)
        cases = [
            (empty, "kit folder is empty"),
            (kit / "key", "containing folder"),
            (self.base / "missing", "folder not found"),
            (Path("secret-input"), "absolute path"),
        ]
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load"),
            patch.object(cli, "require_uninitialized"),
            patch("builtins.print") as output,
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch("builtins.input") as prompt,
        ):
            for folder, hint in cases:
                with (
                    self.subTest(hint=hint),
                    patch.object(sys, "argv", ["daybyday", "setup-code", "--kit", str(folder)]),
                    self.assertRaisesRegex(SystemExit, hint) as error,
                ):
                    cli.main()
                self.assertIn("Setup code unchanged", str(error.exception))
                self.assertNotIn("secret-input", str(error.exception))
                if folder == empty:
                    self.assertIn(str(empty / recovery_kit.NAME), str(error.exception))
                    self.assertIn("--new-kit", str(error.exception))
            prompt.assert_not_called()
            self.assertIn("only in the browser", str(output.call_args_list))
            self.assertEqual(cli.read(digest), original)

    def test_interactive_kit_selection_can_retry_then_decline_replacement(self):
        home, kit, digest = self.setup_code_fixture()
        original = cli.read(digest)
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load"),
            patch.object(cli, "default_data_folder", return_value=self.base),
            patch.object(cli, "require_uninitialized"),
            patch("builtins.print") as output,
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch.object(sys, "argv", ["daybyday", "setup-code"]),
            patch("builtins.input", side_effect=["1", "", str(kit), "mistyped", ""]) as prompt,
        ):
            cli.main()
            self.assertIn("folder not found", str(output.call_args_list))
            self.assertIn("Verified the vault recovery key", str(output.call_args_list))
            self.assertIn("Type y for yes", str(output.call_args_list))
            self.assertNotIn(cli.read(kit / "key").decode(), str(output.call_args_list))
            self.assertEqual(prompt.call_count, 5)
            self.assertIn("existing", prompt.call_args_list[1].args[0])
            self.assertIn("Generate a replacement", prompt.call_args_list[3].args[0])
            self.assertEqual(cli.read(digest), original)

    def test_check_key_prompts_for_the_existing_folder_only_in_a_terminal(self):
        home, kit, _ = self.setup_code_fixture()
        with (
            patch.object(cli, "HOME", home),
            patch.object(cli, "load"),
            patch("builtins.print"),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=False) as tty,
            patch.object(sys, "argv", ["daybyday", "check-key"]),
            patch("builtins.input", return_value=str(kit)) as prompt,
        ):
            with self.assertRaisesRegex(SystemExit, "--kit"):
                cli.main()
            prompt.assert_not_called()
            tty.return_value = True
            cli.main()
            prompt.assert_called_once()
            self.assertIn("existing", prompt.call_args.args[0])

    def test_each_command_has_help_and_kit_help_distinguishes_creation_from_reuse(self):
        parser = cli.command_parser()

        def check_descriptions(parent):
            for action in parent._actions:
                if isinstance(action, argparse._SubParsersAction):
                    for name, child in action.choices.items():
                        self.assertTrue(child.description, name)
                        check_descriptions(child)

        check_descriptions(parser)
        with patch("builtins.print"):
            for command, hint in (
                ("setup", "New or empty"),
                ("setup-code", "existing recovery kit"),
                ("check-key", "existing recovery kit"),
            ):
                with (
                    self.subTest(command=command),
                    patch.object(parser, "exit", side_effect=SystemExit),
                ):
                    with patch.object(sys.stdout, "write") as output, self.assertRaises(SystemExit):
                        parser.parse_args([command, "--help"])
                    self.assertIn(hint, " ".join(output.call_args.args[0].split()))

    def test_setup_code_does_not_treat_an_invalid_session_as_an_empty_vault(self):
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli.ssl, "create_default_context"),
            patch.object(cli.http.client, "HTTPSConnection") as connection,
        ):
            for status, body in (
                (302, b'{"initialized":false}'),
                (200, b"{}"),
                (200, b'{"initialized":0}'),
                (200, b'{"initialized":"false"}'),
                (200, b"null"),
                (200, b"invalid"),
            ):
                response = Mock(status=status)
                response.read.return_value = body
                connection.return_value.getresponse.return_value = response
                with (
                    self.subTest(status=status, body=body),
                    self.assertRaisesRegex(SystemExit, "Could not verify"),
                ):
                    cli.require_uninitialized()
                connection.return_value.close.assert_called()

    def test_guided_setup_retries_invalid_paths_and_intervals(self):
        kit = self.base / "local kit"
        backups = self.base / "daily copies"
        answers = ["relative", str(kit), str(kit / "nested"), str(backups), "0", "169", "six", "12"]
        with (
            patch.object(cli, "HOME", self.base / "configuration"),
            patch("builtins.input", side_effect=answers),
            patch("builtins.print"),
        ):
            self.assertEqual(cli.installation_options(), (kit, backups, 12))
        self.assertFalse(kit.exists() or backups.exists())

    def test_guided_setup_rejects_redirects_and_busy_port_before_publication(self):
        with (
            patch.object(cli, "HOME", self.base / "configuration"),
            patch.object(cli, "build") as build,
            patch.object(cli, "prepare_docker") as docker,
            patch.object(cli, "port_free", return_value=False),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=False) as terminal,
        ):
            with self.assertRaisesRegex(SystemExit, "interactive"):
                cli.guided_start()
            docker.assert_not_called()
            terminal.return_value = True
            with self.assertRaisesRegex(SystemExit, "7443"):
                cli.guided_start()
            build.assert_not_called()

    def test_release_reloads_the_selected_project_before_restart(self):
        (self.base / "config.json").touch()
        conf = {
            "project": "daybyday-fixture",
            "backups": str(self.base),
            "hours": 6,
            "recipient": "test",
        }
        running = {"postgres", "backup", "app"}
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "prepare_docker"),
            patch.object(cli, "load", side_effect=lambda: cli.settings(self.base, conf) or conf),
            patch.object(cli, "database_volume_exists", return_value=True),
            patch.object(cli, "running_services", return_value=running),
            patch.object(cli, "show_certificate"),
            patch.object(cli, "up", return_value=True) as up,
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch("builtins.print"),
            patch.object(cli, "confirm", return_value=True),
            patch.object(cli, "compose") as compose,
            patch.object(cli, "create_installation") as create,
        ):
            compose.side_effect = cli.sp.CalledProcessError(1, ["docker"])
            with self.assertRaisesRegex(SystemExit, "No services were stopped"):
                cli.guided_start()
            compose.assert_called_once_with("build", "postgres", "app", "backup")
            up.assert_not_called()
            projects = []
            compose.side_effect = lambda *args, **kwargs: projects.append(
                (args, os.environ["DAY_PROJECT"])
            )
            cli.guided_start()
            self.assertEqual(
                projects,
                [
                    (("build", "postgres", "app", "backup"), "daybyday-build"),
                    (("down",), conf["project"]),
                ],
            )
            up.assert_called_once_with(conf)
            create.assert_not_called()

    def test_guided_cloudflare_uses_one_compose_connector_and_keeps_access_on_update(self):
        (self.base / "config.json").touch()
        (self.base / "app").mkdir()
        policy = self.base / "app" / "web-access.json"
        conf = {"project": "daybyday-fixture", "backups": str(self.base)}
        token = synthetic_tunnel_token()
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "prepare_docker"),
            patch.object(cli, "load", return_value=conf),
            patch.object(cli, "database_volume_exists", return_value=True),
            patch.object(cli, "running_services", return_value={"app", "postgres", "backup"}),
            patch.object(cli, "show_certificate"),
            patch.object(cli, "build") as build,
            patch.object(cli, "migrate"),
            patch.object(cli, "check_mount"),
            patch.object(cli, "wait_for_tls", return_value=True),
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch.object(cli, "confirm", return_value=True),
            patch("builtins.input", return_value="planner.example.com"),
            patch.object(cli, "read_hidden", side_effect=["invalid", token]) as prompt,
            patch("builtins.print") as output,
            patch.object(cli, "call") as execute,
            patch.object(cli, "compose") as compose,
        ):
            with self.assertRaisesRegex(SystemExit, "Invalid Cloudflare"):
                cli.guided_start(cloudflare=True)
            build.assert_not_called()
            compose.assert_not_called()
            cli.guided_start(cloudflare=True)
            self.assertEqual(cli.configured_tunnel(self.base), "planner.example.com")
            cli.write(policy, "{}")
            for add_connector in (True, False):
                compose.reset_mock()
                cli.guided_start(cloudflare=add_connector)
                self.assertTrue(policy.is_file())
                self.assertEqual(prompt.call_count, 2)
                starts = [c for c in compose.call_args_list if c.args[-1] == "tunnel"]
                self.assertEqual(len(starts), 1)
                self.assertTrue(starts[0].kwargs["include_tunnel"])
                self.assertEqual(starts[0].args[0], "up")
            execute.assert_not_called()
            self.assertIn("http://app:8082", str(output.call_args_list))
            self.assertNotIn(token, str(output.call_args_list))
            self.assertNotIn(token, str(compose.call_args_list))
            self.assertNotIn(token, os.environ.values())

    def test_database_port_conflict_before_setup_identifies_the_busy_port(self):
        for port in (5432, 15432):
            with (
                self.subTest(port=port),
                patch.object(cli, "HOME", self.base / "empty"),
                patch.object(cli, "port_free", side_effect=lambda number=7443: number != port),
                patch.object(cli, "prepare_docker"),
                patch.object(cli, "build") as build,
                patch.object(sys.stdin, "isatty", return_value=True),
                patch.object(sys.stdout, "isatty", return_value=True),
                self.assertRaisesRegex(SystemExit, f"127.0.0.1:{port}"),
            ):
                cli.guided_start()
            build.assert_not_called()

    def test_guided_setup_does_not_replace_missing_database(self):
        (self.base / "config.json").touch()
        conf = {"project": "daybyday-fixture", "backups": str(self.base)}
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "load", return_value=conf),
            patch.object(cli, "call", return_value=b"daybyday-other_pgdata\n"),
            patch.object(cli, "prepare_docker"),
            patch.object(cli, "port_free", return_value=True),
            patch.object(cli, "running_services", return_value=set()),
            patch.object(cli, "build") as build,
            patch.object(sys.stdin, "isatty", return_value=True),
            patch.object(sys.stdout, "isatty", return_value=True),
            patch("builtins.print"),
            patch("builtins.input", return_value="yes") as prompt,
        ):
            with self.assertRaisesRegex(SystemExit, "No database"):
                cli.guided_start()
            self.assertIn("INITIALIZE", prompt.call_args.args[0])
            build.assert_not_called()

    def test_guided_setup_rechecks_directory_aliases_before_creating_keys(self):
        kit = self.base / "kit"
        copies = self.base / "KIT"
        home = self.base / "installation"
        samefile = Path.samefile

        def same_directory(first, second):
            return {first, second} == {kit, copies} or samefile(first, second)

        with (
            patch.object(Path, "samefile", same_directory),
            self.assertRaisesRegex(SystemExit, "separate"),
        ):
            cli.prepare(home, copies, kit, 6)
        self.assertFalse(any(path.is_file() for path in self.base.rglob("*")))

    def test_renew_requires_the_exact_confirmation_in_an_interactive_terminal(self):
        with (
            patch.object(sys, "argv", ["./daybyday", "renew"]),
            patch.object(cli.os, "getuid", return_value=1000),
            patch.object(cli, "HOME", self.base),
            patch.object(cli, "load"),
            patch.object(cli, "local_docker"),
            patch.object(cli, "issue") as issue,
            patch.object(cli, "show_certificate") as show,
            patch.object(sys.stdin, "isatty", return_value=False) as tty,
            patch("builtins.print") as output,
            patch("builtins.input", side_effect=["yes", "RENEW"]) as prompt,
        ):
            with self.assertRaisesRegex(SystemExit, "Cancelled"):
                cli.main()
            prompt.assert_not_called()
            tty.return_value = True
            with self.assertRaisesRegex(SystemExit, "Cancelled"):
                cli.main()
            issue.assert_not_called()
            show.assert_not_called()
            self.assertIn("RENEW", prompt.call_args.args[0])
            self.assertIn("cancel", prompt.call_args.args[0])
            self.assertIn("browser trust", str(output.call_args_list))
            cli.main()
            issue.assert_called_once_with(self.base / "app")
            show.assert_called_once_with()

    def test_readiness_checks_local_mcp_before_setup_and_while_locked(self):
        for initialized in (False, True):
            with (
                self.subTest(initialized=initialized),
                patch.object(cli.ssl, "create_default_context") as context,
                patch.object(cli.http.client, "HTTPSConnection") as connection,
                patch("builtins.print") as output,
            ):
                session = Mock(status=200)
                session.read.return_value = json.dumps(
                    {"initialized": initialized, "unlocked": False}
                ).encode()
                challenge = Mock(status=401)
                challenge.getheader.return_value = 'Bearer realm="DayByDay"'
                connection.return_value.getresponse.side_effect = [session, challenge]
                self.assertIs(cli.wait_for_tls(self.base), initialized)
                self.assertEqual(
                    context.call_args_list, [call(cafile=str(self.base / "app/ca.crt"))] * 2
                )
                self.assertEqual(
                    connection.call_args_list,
                    [call("localhost", 7443, timeout=2, context=context.return_value)] * 2,
                )
                self.assertEqual(
                    connection.return_value.request.call_args_list,
                    [
                        call("GET", "/api/session"),
                        call(
                            "POST",
                            "/api/mcp",
                            body=b"{}",
                            headers={"Content-Type": "application/json"},
                        ),
                    ],
                )
                challenge.getheader.assert_called_once_with("WWW-Authenticate")
                self.assertIn("https://localhost:7443/api/mcp", str(output.call_args_list))
                self.assertIn(
                    "Open https://localhost:7443/ in your browser", str(output.call_args_list)
                )
                self.assertIn("Watchdog", str(output.call_args_list))

    def test_readiness_rejects_untrusted_tls_and_unexpected_mcp_responses(self):
        with (
            patch.object(cli.ssl, "create_default_context"),
            patch.object(cli.http.client, "HTTPSConnection") as connection,
            patch.object(cli.time, "sleep") as sleep,
        ):
            session = Mock(status=200)
            session.read.return_value = b'{"initialized":false}'
            for status in (200, 302, 401, 429):
                challenge = Mock(status=status)
                challenge.getheader.return_value = "Basic"
                connection.return_value.getresponse.side_effect = [session, challenge]
                with self.subTest(status=status), self.assertRaisesRegex(SystemExit, "local MCP"):
                    cli.wait_for_tls(self.base)
            connection.return_value.request.side_effect = cli.ssl.SSLCertVerificationError()
            with self.assertRaisesRegex(SystemExit, "Unexpected certificate"):
                cli.wait_for_tls(self.base)
            sleep.assert_not_called()

    def test_mcp_status_preserves_backup_reporting(self):
        for services, message in (
            ({"postgres"}, "Local MCP stopped"),
            ({"postgres", "app"}, "Could not verify local MCP"),
        ):
            with (
                self.subTest(services=services),
                patch.object(cli, "HOME", self.base),
                patch.object(sys, "argv", ["daybyday", "status"]),
                patch.object(cli, "load"),
                patch.object(cli, "local_docker"),
                patch.object(os, "getuid", return_value=1000),
                patch.object(cli, "running_services", return_value=services),
                patch.object(cli, "compose") as compose,
                patch("builtins.print") as output,
                patch.object(
                    cli.ssl, "create_default_context", side_effect=OSError("private")
                ) as context,
            ):
                cli.main()
                self.assertEqual(context.called, "app" in services)
                self.assertEqual(
                    "Open https://localhost:7443/ in your browser" in str(output.call_args_list),
                    "app" in services,
                )
                self.assertEqual("Watchdog" in str(output.call_args_list), "app" in services)
                self.assertIn(message, str(output.call_args_list))
                self.assertNotIn("private", str(output.call_args_list))
                compose.assert_called_with("run", "--rm", "--no-deps", "-T", "backup", "status")

    def test_cli_private_configuration_and_local_ca(self):
        dirs = [self.base / name for name in ("state", "copies", "kit")]
        with (
            patch.object(cli, "generate_identity", return_value=(b"synthetic", b"recipient")),
            patch.object(cli, "read_hidden", return_value=KIT_PHRASE),
            patch("builtins.print"),
        ):
            token = cli.prepare(*dirs, 6)
            raw = cli.open_kit(dirs[2]).key
        home, _, kit = dirs
        self.assertEqual(
            cli.sha(cli.base64.b64decode(raw)), cli.read(home / "app/recovery.sha256").decode()
        )
        self.assertEqual(cli.sha(token.encode()), cli.read(home / "app/bootstrap.sha256").decode())
        self.assertNotIn(token, (home / "config.json").read_text())
        self.assertFalse((home / "app/sign.pem").exists())
        self.assertFalse((home / "backup/identity").exists())
        cli.load(home)
        cli.openssl(
            "verify",
            "-CAfile",
            home / "app/ca.crt",
            "-verify_hostname",
            "localhost",
            home / "app/tls.crt",
        )
        for path in self.base.rglob("*"):
            self.assertEqual(path.stat().st_mode & 0o777, 0o700 if path.is_dir() else 0o600)
        with self.assertRaises(SystemExit):
            cli.prepare(*dirs, 6)

    def test_access_policy_binds_the_configured_hostname_and_fails_closed(self):
        folder = self.base / "app"
        folder.mkdir()
        policy = folder / "web-access.json"
        cli.write(self.base / "tunnel-hostname", "planner.example.com")
        cli.write(self.base / "tunnel-token", synthetic_tunnel_token())
        args = argparse.Namespace(action="web", team="example", audience="a" * 64)
        with patch.object(cli, "HOME", self.base), patch("builtins.print"):
            cli.tunnel(args)
            self.assertEqual(
                json.loads(cli.read(policy)),
                dict(Hostname="planner.example.com", Team="example", Audience="a" * 64),
            )
            args.team = "invalid.example.org"
            with self.assertRaises(SystemExit):
                cli.tunnel(args)
            args.team = "example"
            args.audience = "invalid"
            with self.assertRaises(SystemExit):
                cli.tunnel(args)
            cli.tunnel(argparse.Namespace(action="web-disable"))
            self.assertFalse(policy.exists())

    def test_compose_no_service_leaks(self):
        os.environ.update(DAY_MCP_HOSTNAME="untrusted.example.com", COMPOSE_PROFILES="tunnel")
        cli.settings(
            self.base,
            dict(
                project="daybyday-tests",
                hours=6,
                backups=str(self.base / "backup path"),
                recipient="test",
            ),
        )
        graph = json.loads(
            cli.compose("--profile", "tools", "config", "--format", "json", capture=True)
        )
        services = graph["services"]
        self.assertNotIn("tunnel", services)
        self.assertEqual(services["app"]["environment"]["DAY_MCP_HOSTNAME"], "")
        self.assertEqual(os.environ["DAY_MCP_HOSTNAME"], "")
        self.assertNotIn("COMPOSE_PROFILES", os.environ)
        self.assertEqual(
            set(name for name, service in services.items() if "profiles" not in service),
            {"app", "backup", "postgres"},
        )
        self.assertTrue(graph["networks"]["local"]["internal"])
        options = graph["networks"]["web"]["driver_opts"]
        self.assertEqual(options["com.docker.network.bridge.host_binding_ipv4"], "127.0.0.1")
        self.assertEqual(options["com.docker.network.bridge.enable_ip_masquerade"], "true")
        database = graph["networks"]["db"]["driver_opts"]
        self.assertEqual(database["com.docker.network.bridge.enable_ip_masquerade"], "false")
        self.assertEqual(database["com.docker.network.bridge.host_binding_ipv4"], "127.0.0.1")
        bridges = {"app": {"web"}, "postgres": {"db"}}
        expected = {
            "app": {(8443, "127.0.0.1", "7443", "tcp")},
            "postgres": {(5432, "127.0.0.1", "5432", "tcp"), (5432, "127.0.0.1", "15432", "tcp")},
        }
        for name, service in services.items():
            self.assertNotIn("privileged", service)
            self.assertEqual(set(service["networks"]), {"local"} | bridges.get(name, set()))
            bindings = {
                (p["target"], p["host_ip"], p["published"], p["protocol"])
                for p in service.get("ports", [])
            }
            self.assertEqual(bindings, expected.get(name, set()))
            if name == "app":
                writable = [volume for volume in service["volumes"] if not volume.get("read_only")]
                self.assertEqual([v["target"] for v in writable], ["/run/google"])
                self.assertEqual(writable[0]["source"], str(self.base / "google"))
                self.assertEqual(service["environment"]["DAY_GOOGLE_DIR"], "/run/google")
            for volume in service["volumes"]:
                self.assertNotIn("docker.sock", volume["source"])
                self.assertFalse(volume["target"].startswith("/kit"))
        self.assertIn("/var/lib/postgresql", [v["target"] for v in services["postgres"]["volumes"]])
        permissions = services["permissions"]
        self.assertEqual(permissions["command"], ["permissions"])
        self.assertEqual(permissions["environment"]["PGUSER"], "migrator")
        (credential,) = permissions["volumes"]
        self.assertEqual(credential["source"], str(self.base / "migrator/database"))
        self.assertEqual(credential["target"], "/run/day/database")
        self.assertTrue(credential["read_only"])
        self.assertFalse(credential["bind"]["create_host_path"])

    def test_maintenance_and_restore_database_has_no_host_ports(self):
        cli.settings(
            self.base,
            dict(
                project="daybyday-tests",
                hours=6,
                backups=str(self.base / "backup path"),
                recipient="test",
            ),
        )
        graph = json.loads(
            cli.compose(
                "--profile", "tools", "config", "--format", "json", isolated=True, capture=True
            )
        )
        for name in ("postgres", "recovery", "migrate", "permissions"):
            service = graph["services"][name]
            self.assertFalse(service.get("ports"))
            self.assertEqual(set(service["networks"]), {"local"})
        self.assertTrue(graph["networks"]["local"]["internal"])
        for publish in (False, True):
            with patch.object(cli, "compose", return_value=b"") as compose:
                if publish:
                    cli.migrate(publish_database=True)
                else:
                    cli.migrate()
                compose.assert_any_call(
                    "up", "-d", "--wait", "--no-build", "postgres", isolated=not publish
                )

    def test_connector_has_only_its_token_and_isolated_networks(self):
        cli.settings(
            self.base,
            dict(
                project="daybyday-tests",
                hours=6,
                backups=str(self.base / "backup path"),
                recipient="test",
            ),
        )
        os.environ["DAY_MCP_HOSTNAME"] = "mcp.example.com"
        graph = json.loads(
            cli.compose("config", "--format", "json", include_tunnel=True, capture=True)
        )
        app, connector = graph["services"]["app"], graph["services"]["tunnel"]
        self.assertEqual(app["environment"]["DAY_MCP_HOSTNAME"], "mcp.example.com")
        self.assertEqual(app["environment"]["ASPNETCORE_URLS"], "https://+:8443")
        (port,) = app["ports"]
        self.assertEqual(
            (port["target"], port["host_ip"], port["published"]), (8443, "127.0.0.1", "7443")
        )
        self.assertEqual(set(app["networks"]), {"local", "web", "mcp"})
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
        for name in ("backup", "postgres"):
            self.assertTrue(
                set(connector["networks"]).isdisjoint(graph["services"][name]["networks"])
            )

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
            self.assertIn("https://mcp.example.com/api/mcp", str(output.call_args_list))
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
                "POST", "/api/mcp", body=b"{}", headers={"Content-Type": "application/json"}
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

    def test_recovery_does_not_inherit_or_enable_a_tunnel(self):
        os.environ.update(DAY_MCP_HOSTNAME="mcp.example.com", COMPOSE_PROFILES="tunnel")
        home = self.base / "restore"
        cli.prepare(home, self.base / "copies", self.base / "kit", 6, dry=True)
        cli.write(home / "restoring", "fixture")
        self.assertEqual(os.environ["DAY_MCP_HOSTNAME"], "")
        self.assertEqual(cli.configured_tunnel(home), "")
        with self.assertRaisesRegex(SystemExit, "Recovery is incomplete"):
            cli.load(home)
        with (
            patch.object(cli, "load", side_effect=SystemExit("Blocked")) as load,
            patch.object(os, "getuid", return_value=1000),
            patch.object(cli, "tunnel") as action,
        ):
            for args in (["up"], ["tunnel", "configure", "--hostname", "mcp.example.com"]):
                with patch.object(sys, "argv", ["daybyday", *args]), self.assertRaises(SystemExit):
                    cli.main()
                load.assert_called_with(incomplete=False)
            action.assert_not_called()

    def test_tunnel_starts_only_after_local_tls_and_survives_down(self):
        cli.write(self.base / "tunnel-hostname", "mcp.example.com")
        cli.write(self.base / "tunnel-token", synthetic_tunnel_token())
        order = []
        hostname = cli.configured_tunnel(self.base)
        with (
            patch.object(cli, "HOME", self.base),
            patch.object(os, "getuid", return_value=1000),
            patch.object(cli, "configured_tunnel", return_value=hostname) as configured,
            patch.object(cli, "load", return_value={"backups": str(self.base)}),
            patch.object(cli, "local_docker"),
            patch.object(cli, "validate"),
            patch.object(cli, "check_mount"),
            patch.object(cli, "migrate"),
            patch.object(
                cli, "compose", side_effect=lambda *args, **kw: order.append(args[-1])
            ) as compose,
            patch.object(cli, "wait_for_tls", side_effect=lambda home: order.append("tls")) as tls,
            patch("builtins.print"),
            patch.object(sys, "argv", ["daybyday", "up"]),
        ):
            cli.main()
            self.assertEqual(order, ["backup", "tls", "tunnel"])
            self.assertIn("--wait", compose.call_args.args)
            self.assertEqual(os.environ["DAY_MCP_HOSTNAME"], "mcp.example.com")
            sys.argv[1] = "down"
            cli.main()
            compose.assert_called_with("down", include_tunnel=True)
            sys.argv[1] = "up"
            tls.side_effect = SystemExit("TLS failed")
            with self.assertRaisesRegex(SystemExit, "TLS failed"):
                cli.main()
            configured.return_value = ""
            tls.side_effect = None
            cli.main()
            self.assertEqual(order.count("tunnel"), 1)
            self.assertEqual(os.environ["DAY_MCP_HOSTNAME"], "")
            self.assertFalse(compose.call_args.kwargs["include_tunnel"])
        self.assertEqual(cli.configured_tunnel(self.base), hostname)

    def test_up_requires_successful_migrations_then_permissions(self):
        for step, expected in (
            ("migrate", ["migrate"]),
            ("permissions", ["migrate", "permissions"]),
        ):

            def compose(*args, **options):
                if args[-1] == step:
                    raise cli.sp.CalledProcessError(1, args)
                return b""

            with (
                self.subTest(step=step),
                patch.object(sys, "argv", ["daybyday", "up"]),
                patch.object(cli, "HOME", self.base),
                patch.object(os, "getuid", return_value=1000),
                patch.object(cli, "validate"),
                patch.object(cli, "load", return_value={"backups": str(self.base)}),
                patch.object(cli, "local_docker"),
                patch.object(cli, "check_mount"),
                patch.object(cli, "wait_for_tls") as wait,
                patch.object(cli, "compose", side_effect=compose) as calls,
            ):
                with self.assertRaises(cli.sp.CalledProcessError):
                    cli.main()
                self.assertEqual(
                    [call.args[-1] for call in calls.call_args_list if call.args[0] == "run"],
                    expected,
                )
                self.assertFalse(
                    any(
                        call.args[0] == "up" and "app" in call.args for call in calls.call_args_list
                    )
                )
                wait.assert_not_called()

    def test_permissions_only_run_the_bundled_script_as_migrator(self):
        (self.base / "database").write_text("synthetic")
        with patch.object(backup, "CONFIG", self.base), patch.object(backup, "run") as run:
            for role in ("dayapp", "daybackup"):
                os.environ["PGUSER"] = role
                with self.assertRaises(ValueError):
                    backup.main(["permissions"])
            os.environ["PGUSER"] = "migrator"
            with self.assertRaises(ValueError):
                backup.main(["permissions", "/tmp/other.sql"])
            run.assert_not_called()
            backup.main(["permissions"])
            run.assert_called_once_with(
                "psql", "-Xqw", "-v", "ON_ERROR_STOP=1", "-f", "/opt/day/permissions.sql"
            )

    def test_backup_requires_database_and_worker_before_requesting(self):
        for running, missing, hint in (
            (b"", "PostgreSQL and the backup worker", "./daybyday up"),
            (b"postgres\n", "backup worker", "./daybyday up"),
            (b"app\npostgres\n", "backup worker", "./daybyday down"),
            (b"backup\n", "PostgreSQL", "./daybyday down"),
        ):
            with (
                self.subTest(running=running),
                patch.object(cli, "compose", return_value=running) as compose,
            ):
                with self.assertRaises(SystemExit) as error:
                    cli.request_backup()
                self.assertIn(missing, str(error.exception))
                self.assertIn(hint, str(error.exception))
                self.assertEqual([call.args[0] for call in compose.call_args_list], ["ps"])

    def test_backup_returns_only_the_id_with_app_stopped(self):
        identifier = str(uuid.uuid4())
        with (
            patch.object(
                cli, "compose", side_effect=[b"backup\npostgres\n", identifier.encode() + b"\n"]
            ) as compose,
            patch("builtins.print") as output,
        ):
            cli.request_backup()
        self.assertEqual(compose.call_args.args[-2:], ("backup", "request"))
        output.assert_called_once_with(identifier)

    def test_backup_distinguishes_missing_vault_from_unconfirmed_request(self):
        running = b"postgres\napp\nbackup\n"
        failure = cli.sp.CalledProcessError(1, ["docker"], stderr=b"private details")
        for responses, hint in (
            ([failure], "Docker"),
            ([running, b"\n"], "create your vault"),
            ([running, failure], "./daybyday status"),
            ([running, b"private details"], "./daybyday status"),
        ):
            with (
                self.subTest(hint=hint),
                patch.object(cli, "compose", side_effect=responses),
                patch("builtins.print") as output,
            ):
                with self.assertRaises(SystemExit) as error:
                    cli.request_backup()
                self.assertIn(hint, str(error.exception))
                self.assertNotIn("private details", str(error.exception))
                output.assert_not_called()

    def test_backup_excludes_all_schema_markers_and_ef_histories(self):
        for schema in ("security", "planning", "automation", "operations"):
            self.assertIn(f"{schema}.migrations", backup.EXCLUDE)
            self.assertIn(f"{schema}.ef_migrations", backup.EXCLUDE)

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
        for producer, sink in (
            ("raise SystemExit(1)", "import sys; sys.stdin.read()"),
            ("print('some bytes')", "raise SystemExit(1)"),
        ):
            with self.assertRaises(ValueError):
                backup.pipe([sys.executable, "-c", producer], [sys.executable, "-c", sink])

    def test_backup_checks_the_binary_signature_before_publishing_the_pair(self):
        recipient = b"synthetic recipient"
        (self.base / "recipient").write_bytes(recipient)
        os.environ["DAY_RECIPIENT_ID"] = backup.sha(recipient)
        archive = self.base / "copies"
        archive.mkdir()
        ciphertext = b"synthetic ciphertext" * 10
        signature = b"\t\x00signature\n"

        def write_ciphertext(source, sink, *, stdout):
            self.assertEqual(source[0], "pg_dump")
            self.assertEqual(sink, ["age", "-r", recipient.decode()])
            stdout.write(ciphertext)

        with (
            patch.object(backup, "ROOT", archive),
            patch.object(backup, "CONFIG", self.base),
            patch.object(backup, "versions", return_value=19),
            patch.object(backup, "sql", return_value="1"),
            patch.object(backup.shutil, "disk_usage", return_value=Mock(free=100 * 1024**2)),
            patch.object(backup, "pipe", side_effect=write_ciphertext),
            patch.object(backup.sp, "run", return_value=Mock(stdout=signature)),
            patch.object(backup, "verify_signature", side_effect=[ValueError, None]) as verify,
            patch.object(backup, "publish", wraps=backup.publish) as publish,
        ):
            with self.assertRaises(ValueError):
                backup.create("test")
            publish.assert_not_called()
            self.assertEqual(list(archive.iterdir()), [])

            self.assertEqual(backup.create("test"), len(ciphertext))
            data = archive / "test.age"
            metadata = archive / "test.json"
            self.assertEqual([step.args[1] for step in publish.call_args_list], [data, metadata])
            self.assertEqual(data.read_bytes(), ciphertext)
            record = json.loads(metadata.read_bytes())
            payload = base64.b64decode(record["payload"])
            self.assertEqual(json.loads(payload)["sha256"], backup.sha(ciphertext))
            self.assertEqual(base64.b64decode(record["signature"]), signature)
            verify.assert_called_with(payload, signature, self.base / "verify.pem")

    def test_no_publication_on_recipient_swap_or_low_space(self):
        (self.base / "recipient").write_bytes(b"recipient")
        os.environ["DAY_RECIPIENT_ID"] = "wrong"
        with (
            patch.object(backup, "versions", return_value=19),
            patch.object(backup, "sql", return_value="1"),
            patch.object(backup, "ROOT", self.base),
            patch.object(backup, "CONFIG", self.base),
            patch.object(backup.shutil, "disk_usage") as disk,
        ):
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
