"""Exercise the POSIX launcher with a disposable checkout and synthetic host tools."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[3]


def executable(path, script):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text("#!/bin/sh\n" + script + "\n")
    path.chmod(0o700)


class LauncherTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory(prefix="day setup ")
        self.addCleanup(directory.cleanup)
        self.home = Path(directory.name).resolve()
        checkout = self.home / "local project"
        for name in ("setup.sh", "devops/local/docker/host.sh"):
            (checkout / name).parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(ROOT / name, checkout / name)
        self.launcher = checkout / "setup.sh"
        executable(checkout / "daybyday", 'echo "daybyday $*"; openssl version')

        self.bin = self.home / "tools"
        self.bin.mkdir()
        (self.bin / "dirname").symlink_to(shutil.which("dirname", path="/bin:/usr/bin"))
        self.env = {"HOME": str(self.home), "PATH": str(self.bin), "SYSTEM": "Linux"}
        executable(self.bin / "id", "echo 1000")
        executable(self.bin / "uname", '[ "$1" = -m ] && echo "${CPU:-x86_64}" || echo "$SYSTEM"')
        executable(self.bin / "python3", "exit 0")
        executable(self.bin / "openssl", "echo OpenSSL 3.5.0")
        executable(self.bin / "docker", 'echo "docker $*" >> "$HOME/probes"')
        blocked = 'echo install >> "$HOME/changes"; exit 1'
        executable(self.bin / "sudo", blocked)
        executable(self.bin / "brew", 'if [ "$1" = --prefix ]; then echo "$HOME/brew"; exit 0; fi\n' + blocked)

    def launch(self, *args, answer=b"n\n"):
        master, slave = os.openpty()
        try:
            os.write(master, answer)
            result = subprocess.run([self.launcher, *args], cwd=self.home, env=self.env, timeout=5,
                                    stdin=slave, stdout=slave, stderr=slave)
            os.set_blocking(master, False)
            output = os.read(master, 8192).decode()
        finally:
            os.close(slave)
            os.close(master)
        self.assertFalse((self.home / "changes").exists(), output)
        return result.returncode, output

    def test_help_requires_no_terminal_or_installation(self):
        result = subprocess.run([self.launcher, "--help"], cwd=self.home, env=self.env, timeout=5,
                                stdin=subprocess.DEVNULL, capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("setup.sh", result.stdout)
        self.assertIn("--prerequisites-only", result.stdout)
        for name in ("probes", "changes"):
            self.assertFalse((self.home / name).exists())

    def test_prerequisites_only_checks_plugins_without_launching_daybyday(self):
        status, output = self.launch("--prerequisites-only")
        self.assertEqual(status, 0, output)
        self.assertIn("Host tools are ready", output)
        self.assertNotIn("daybyday start", output)
        self.assertEqual((self.home / "probes").read_text().splitlines(),
                         ["docker compose version", "docker buildx version"])

    def test_prerequisites_only_stops_when_a_package_is_declined(self):
        self.env.update(SYSTEM="Darwin", CPU="arm64")
        executable(self.bin / "openssl", "echo LibreSSL 3.3.6")
        status, output = self.launch("--prerequisites-only", answer=b"n\n")
        self.assertNotEqual(status, 0, output)
        self.assertIn("Install openssl@3 with Homebrew?", output)
        self.assertIn("Setup cancelled", output)
        self.assertNotIn("daybyday start", output)

    def test_prerequisites_only_rejects_extra_arguments_before_tool_checks(self):
        status, output = self.launch("--prerequisites-only", "start")
        self.assertNotEqual(status, 0, output)
        self.assertIn("--help", output)
        self.assertFalse((self.home / "probes").exists())

    def test_linux_starts_from_another_directory(self):
        status, output = self.launch()
        self.assertEqual(status, 0, output)
        self.assertIn("daybyday start", output)
        probes = (self.home / "probes").read_text().splitlines()
        self.assertIn("docker compose version", probes)
        self.assertIn("docker buildx version", probes)

    def test_macos_uses_homebrew_openssl_instead_of_libressl(self):
        self.env.update(SYSTEM="Darwin", CPU="arm64")
        executable(self.bin / "openssl", "echo LibreSSL 3.3.6")
        executable(self.home / "brew/opt/openssl@3/bin/openssl", "echo OpenSSL 3.5.1")
        status, output = self.launch()
        self.assertEqual(status, 0, output)
        self.assertIn("daybyday start", output)
        self.assertIn("OpenSSL 3.5.1", output)

    def test_declining_missing_package_stops_before_install_or_start(self):
        self.env["SYSTEM"] = "Darwin"
        executable(self.bin / "openssl", "echo LibreSSL 3.3.6")
        status, output = self.launch()
        self.assertNotEqual(status, 0, output)
        self.assertIn("openssl", output.lower())
        self.assertIn("cancelled", output.lower())
        self.assertNotIn("daybyday start", output)

    def test_linux_installs_only_the_missing_package_after_confirmation(self):
        executable(self.bin / "openssl", 'test -e "$HOME/installed" && echo OpenSSL 3.5.0')
        executable(self.bin / "apt-get", "exit 1")
        executable(self.bin / "sudo", """
            echo "$*" >> "$HOME/packages"
            case "$*" in
                'apt-get update') ;;
                'apt-get install --no-remove openssl') : > "$HOME/installed" ;;
                *) exit 1 ;;
            esac
        """)
        status, output = self.launch(answer=b"y\n")
        self.assertEqual(status, 0, output)
        self.assertIn("daybyday start", output)
        self.assertEqual((self.home / "packages").read_text().splitlines(),
                         ["apt-get update", "apt-get install --no-remove openssl"])

    def test_macos_can_install_missing_openssl_and_continue(self):
        self.env["SYSTEM"] = "Darwin"
        executable(self.bin / "openssl", "echo LibreSSL 3.3.6")
        executable(self.home / "brew/opt/openssl@3/bin/openssl",
                   'test -e "$HOME/installed" && echo OpenSSL 3.5.0')
        executable(self.bin / "brew", """
            case "$*" in
                '--prefix') echo "$HOME/brew" ;;
                'install openssl@3') : > "$HOME/installed" ;;
                *) exit 1 ;;
            esac
        """)
        status, output = self.launch(answer=b"y\n")
        self.assertEqual(status, 0, output)
        self.assertIn("OpenSSL 3.5.0", output)


if __name__ == "__main__":
    unittest.main()
