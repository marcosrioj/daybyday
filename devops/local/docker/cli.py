"""DayByDay operator for a local installation and its optional MCP tunnel."""

import argparse
import base64
import fcntl
import getpass
import hashlib
import http.client
import json
import os
import platform
import re
import secrets
import shlex
import shutil
import socket
import ssl
import subprocess as sp
import sys
import tempfile
import time
import uuid
import warnings
from contextlib import ExitStack, contextmanager
from datetime import datetime, timezone
from pathlib import Path

HERE = Path(__file__).resolve().parent
# The isolated interpreter excludes even the script's own directory.
if sys.flags.isolated:
    sys.path.insert(0, str(HERE))
import recovery_kit  # noqa: E402

REPO = HERE.parents[2]
HOME = Path(os.getenv("DAY_HOME", Path.home() / ".local/share/daybyday"))
DEFAULT_BACKUPS = Path.home() / "DayByDay/backups"
IMAGE = "daybyday-backup:local"
DATABASE_PORTS = (5432, 15432)


def check(condition, message):
    if not condition:
        raise SystemExit(message)


def call(*args, data=None, capture=False, **options):
    return sp.run(
        args,
        input=data,
        check=True,
        stdout=sp.PIPE if capture else None,
        env={**os.environ, "COMPOSE_DISABLE_ENV_FILE": "1", "COMPOSE_PARALLEL_LIMIT": "2"},
        **options,
    ).stdout


def contains(directory, path):
    # Existing directories can have multiple spellings on case-insensitive volumes.
    return path.is_relative_to(directory) or (
        directory.exists()
        and any(part.exists() and part.samefile(directory) for part in (path, *path.parents))
    )


def validate(path, *, private=True, exists=True, empty=False):
    check(
        path.is_absolute()
        and path == path.resolve()
        and not contains(REPO, path)
        and not contains(path, REPO)
        and not any(ord(c) < 32 for c in str(path)),
        "Use a canonical absolute path outside the repository with no symbolic links.",
    )
    for part in path.parts:
        check(
            not part.lower().startswith(
                ("onedrive", "dropbox", "google drive", "googledrive", "icloud", "mobile documents")
            ),
            "Choose a folder that does not sync with an external service.",
        )
    if exists or path.exists():
        check(path.is_dir(), "Missing or invalid folder.")
        if private:
            check(
                path.stat().st_uid == os.getuid(),
                "Choose a configuration or backup folder owned by your account.",
            )
            check(
                empty or path.stat().st_mode & 0o777 == 0o700,
                "The configuration or backup folder is accessible to other accounts. Check its permissions.",
            )
        if empty:
            check(not any(path.iterdir()), "Choose a new or empty folder.")


def make_dir(path, *, private=True):
    validate(path, private=private, exists=False, empty=True)
    path.mkdir(parents=True, mode=0o700, exist_ok=True)
    if private:
        fd = os.open(path, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW)
        try:
            check(
                os.fstat(fd).st_uid == os.getuid() and not os.listdir(fd),
                "Choose a new or empty private folder owned by your account.",
            )
            if os.fstat(fd).st_mode & 0o777 != 0o700:
                os.fchmod(fd, 0o700)
        finally:
            os.close(fd)
    validate(path, private=private)
    check(
        os.access(path, os.W_OK | os.X_OK),
        "Cannot write to the selected folder. Check that the drive is writable.",
    )


def separate(*paths):
    for index, path in enumerate(paths):
        for other in paths[index + 1 :]:
            check(
                not contains(other, path) and not contains(path, other),
                "Use separate, non-nested folders for the configuration, backups and recovery kit.",
            )


def write(path, data):
    with path.open("xb") as file:
        file.write(data.encode() if isinstance(data, str) else data)
        file.flush()
        os.fsync(file.fileno())


def read(path):
    check(
        path.is_file()
        and not path.is_symlink()
        and path.stat().st_uid == os.getuid()
        and path.stat().st_mode & 0o777 == 0o600,
        f"Missing or invalid private file ({path.name}).",
    )
    return path.read_bytes()


def sha(data):
    return hashlib.sha256(data).hexdigest()


def openssl(*args):
    return call("openssl", *args, capture=True, stderr=sp.DEVNULL)


def issue(app):
    # A fresh local issuer signs only this leaf. Discard the signing key.
    with tempfile.TemporaryDirectory(dir=app.parent) as tmp:
        tmp = Path(tmp)
        ca, csr, ext = tmp / "issuer", tmp / "request", tmp / "ext"
        openssl(
            "req",
            "-new",
            "-x509",
            "-nodes",
            "-newkey",
            "rsa:3072",
            "-subj",
            "/CN=DayByDay Local " + secrets.token_hex(6),
            "-days",
            "365",
            "-addext",
            "basicConstraints=critical,CA:TRUE,pathlen:0",
            "-addext",
            "keyUsage=critical,keyCertSign,cRLSign",
            "-keyout",
            ca,
            "-out",
            tmp / "ca.crt",
        )
        openssl(
            "req",
            "-new",
            "-nodes",
            "-newkey",
            "rsa:2048",
            "-subj",
            "/CN=localhost",
            "-keyout",
            tmp / "tls.key",
            "-out",
            csr,
        )
        write(
            ext,
            "basicConstraints=critical,CA:FALSE\nextendedKeyUsage=serverAuth\n"
            "subjectAltName=DNS:localhost,IP:127.0.0.1\n",
        )
        openssl(
            "x509",
            "-req",
            "-in",
            csr,
            "-CA",
            tmp / "ca.crt",
            "-CAkey",
            ca,
            "-CAcreateserial",
            "-days",
            "180",
            "-extfile",
            ext,
            "-out",
            tmp / "tls.crt",
        )
        openssl(
            "verify", "-CAfile", tmp / "ca.crt", "-verify_hostname", "localhost", tmp / "tls.crt"
        )
        for name in ("tls.key", "tls.crt", "ca.crt"):
            (tmp / name).replace(app / name)


def renew_certificate():
    check(sys.stdin.isatty(), "Cancelled. Run ./daybyday renew in an interactive terminal.")
    print(
        "Renewal replaces the local HTTPS certificate and its CA. You will need to update browser trust."
    )
    check(
        input("Type RENEW to confirm, or press Return to cancel > ") == "RENEW",
        "Cancelled. The certificates are unchanged.",
    )
    issue(HOME / "app")
    print("Remove the old trust entry from your browser.")
    show_certificate()
    print("Run ./daybyday down if the services are running, then ./daybyday up.")


def generate_identity():
    generator = (
        "docker",
        "run",
        "--rm",
        "--pull",
        "never",
        "--network",
        "none",
        "--read-only",
        "--log-driver",
        "none",
        "--cap-drop",
        "ALL",
        "--security-opt",
        "no-new-privileges",
        "--entrypoint",
        "age-keygen",
        "-i",
        IMAGE,
    )
    secret = call(*generator, capture=True, stderr=sp.DEVNULL)
    recipient = call(*generator, "-y", capture=True, data=secret).strip()
    return secret, recipient


def new_kit_passphrase():
    print(
        "Choose a separate passphrase for the encrypted recovery kit. You will need it to open the kit."
    )
    print(
        "Use 16 to 256 characters with at least six distinct characters. DayByDay cannot reset it."
    )
    phrase = read_hidden("Enter a new kit passphrase")
    check(
        16 <= len(phrase.strip()) and len(phrase) <= 256 and len(set(phrase)) >= 6,
        "Use 16 to 256 characters with at least six distinct characters.",
    )
    check(
        phrase == read_hidden("Repeat the new kit passphrase"), "The kit passphrases do not match."
    )
    return phrase


def open_kit(folder, *, key_only=False):
    validate(folder, private=False)
    bundle = folder / recovery_kit.NAME
    if os.path.lexists(bundle):
        data = recovery_kit.read_file(bundle)
        material = recovery_kit.decrypt(
            data, read_hidden("Enter the kit passphrase for recovery.dby")
        )
        return material.recovery if key_only else material
    if not os.path.lexists(folder / "key"):
        reason = (
            "The kit folder is empty."
            if not any(folder.iterdir())
            else "The kit folder has no recovery.dby or 'key' file."
        )
        raise SystemExit(f"{reason} Expected {bundle}")
    print("This legacy kit is unencrypted. Use ./daybyday encrypt-kit to make an encrypted copy.")
    if key_only:
        return recovery_kit.decode_key(recovery_kit.read_file(folder / "key", 256))
    return recovery_kit.legacy(folder)


def write_kit_file(path, data, undo):
    # Exclusive creation works on drives without hard links. Never remove a replacement file.
    def remove_created(created):
        try:
            if os.path.samestat(created, path.lstat()):
                path.unlink()
        except FileNotFoundError:
            pass

    try:
        with path.open("xb") as file:
            undo.callback(remove_created, os.fstat(file.fileno()))
            file.write(data)
            file.flush()
            os.fsync(file.fileno())
        check(recovery_kit.read_file(path) == data, "Could not verify the saved kit file.")
    except OSError:
        raise SystemExit(
            "Could not write the kit file. Check free space and write access on the selected drive."
        ) from None


def write_kit(folder, material, passphrase, undo):
    encrypted = recovery_kit.encrypt(material, passphrase)
    write_kit_file(folder / recovery_kit.NAME, encrypted, undo)


def copy_kit(args):
    public_only = args.command == "export-verification"
    target = args.out if public_only else args.new_kit
    validate(target, private=False, exists=False, empty=True)
    paths = [args.kit, target, HOME]
    if (HOME / "config.json").is_file():
        paths.append(Path(load(incomplete=True)["backups"]))
    separate(*paths)
    material = open_kit(args.kit)
    if not public_only:
        phrase = new_kit_passphrase()
    make_dir(target, private=False)
    separate(*paths)
    with ExitStack() as undo:
        if public_only:
            write_kit_file(target / "verify.pem", material.public, undo)
            write_kit_file(target / "verify.sha256", material.fingerprint.encode(), undo)
            print("Exported only the public verification files to", target)
        else:
            write_kit(target, material, phrase, undo)
            print("Encrypted copy saved to", target / recovery_kit.NAME)
            print(
                "The original files and keys are unchanged. Any existing plaintext copies remain unencrypted."
            )
        undo.pop_all()
    print("Backup verification key • SHA-256 fingerprint", material.fingerprint)


def settings(home, conf):
    os.environ.update(
        DAY_HOME=str(home),
        DAY_BACKUPS=conf["backups"],
        DAY_HOURS=str(conf["hours"]),
        DAY_PROJECT=conf["project"],
        DAY_UID=str(os.getuid()),
        DAY_GID=str(os.getgid()),
        DAY_RECIPIENT_ID=conf["recipient"],
        DAY_MCP_HOSTNAME="",
    )
    os.environ.pop("COMPOSE_PROFILES", None)
    os.environ.pop("DAY_SOURCE", None)
    os.environ.pop("DAY_MIGRATOR", None)


def compose(*args, include_tunnel=False, isolated=False, **options):
    isolation = ("-f", HERE / "compose.isolated.yml") if isolated else ()
    overlay = ("-f", HERE / "compose.tunnel.yml", "--profile", "tunnel") if include_tunnel else ()
    return call(
        "docker",
        "compose",
        "--env-file",
        "/dev/null",
        "--project-name",
        os.environ["DAY_PROJECT"],
        "-f",
        HERE / "compose.yml",
        *isolation,
        *overlay,
        *args,
        **options,
    )


def compose_tempdir(prefix):
    # Docker Desktop may not share the host's /tmp with the containers.
    return tempfile.TemporaryDirectory(prefix=prefix, dir=os.getenv("TMPDIR") or Path.home())


def load(home=HOME, *, incomplete=False):
    check(
        (home / "config.json").is_file(),
        "No installation configuration found. Check DAY_HOME or run ./setup.sh for a new installation.",
    )
    validate(home)
    conf = json.loads(read(home / "config.json"))
    check(re.fullmatch("daybyday-[a-f0-9]{16}", conf["project"]), "Invalid local project.")
    check(1 <= conf["hours"] <= 168, "Invalid backup interval.")
    if not incomplete:
        check(
            not (home / "restoring").exists(),
            "Recovery is incomplete. Do not start this installation.",
        )
    settings(home, conf)
    return conf


def local_docker():
    # Pin the selected Unix socket for all later commands, even if another
    # terminal changes the active Docker context during a recovery.
    endpoint = os.getenv("DOCKER_HOST")
    if not endpoint or os.getenv("DOCKER_CONTEXT"):
        endpoint = (
            call(
                "docker",
                "context",
                "inspect",
                "--format",
                "{{.Endpoints.docker.Host}}",
                capture=True,
            )
            .decode()
            .strip()
        )
    check(
        endpoint.startswith("unix:///") and not any(ord(c) < 32 for c in endpoint),
        "Use a local Docker daemon over a Unix socket. Remote contexts are blocked.",
    )
    os.environ.pop("DOCKER_CONTEXT", None)
    os.environ["DOCKER_HOST"] = endpoint
    os.environ.pop("BUILDX_BUILDER", None)


def docker_ready():
    local_docker()
    check(os.getuid() != 0, "Run as a local, non-root user.")
    check(
        platform.machine().lower() in ("arm64", "aarch64", "amd64", "x86_64"),
        "Unsupported architecture.",
    )
    call("docker", "compose", "version")
    info = json.loads(call("docker", "info", "--format", "{{json .SecurityOptions}}", capture=True))
    check(
        not any("rootless" in item for item in info),
        "Rootless UID mapping has not been validated. Keep permissions private. Use Docker Desktop "
        "or Docker Engine with a matching UID.",
    )
    version = call(
        "docker", "version", "--format", "{{.Server.Version}} {{.Server.Arch}}", capture=True
    )
    print(version.decode().strip())
    check(int(version.split(b".")[0]) >= 28, "Use Docker Engine 28 or later.")


def enough(path):
    free = shutil.disk_usage(path).free
    print(f"Free space in the backup folder is {free // (1024**2)} MiB")
    check(free > 64 * 1024**2, "Insufficient disk space.")


def check_mount():
    # Older installations have no Google grant directory. Keep it out of backups and the app's key mount.
    google = Path(os.environ["DAY_HOME"]) / "google"
    if google.exists():
        validate(google)
    else:
        make_dir(google)
    # Only the backup service creates a probe. The application must see
    # precisely its bytes on a read-only bind under the configured uid.
    marker = ".probe-" + secrets.token_hex(8)
    probe = ("run", "--no-deps", "--rm", "-T")
    try:
        compose(
            *probe,
            "--entrypoint",
            "sh",
            "backup",
            "-c",
            'umask 077; printf probe > "/backups/$1"',
            "sh",
            marker,
        )
        compose(
            *probe,
            "--entrypoint",
            "sh",
            "app",
            "-c",
            'test "$(cat "/backups/$1")" = probe && ! test -w /backups '
            "&& test -r /run/day/database && test -r /run/day/tls.key",
            "sh",
            marker,
        )
    finally:
        compose(*probe, "--entrypoint", "sh", "backup", "-c", 'rm -f "/backups/$1"', "sh", marker)


def prepare(home, backups, kit, hours, *, recover=None, dry=False):
    separate(home, backups, kit)
    for directory in (home, backups, kit):
        validate(directory, private=directory != kit, exists=False, empty=True)
    check(1 <= hours <= 168, "Choose a backup interval between 1 and 168 hours.")
    for directory in (home, backups, kit):
        make_dir(directory, private=directory != kit)
    # Recheck file identities before writing any keys into newly created folders.
    separate(home, backups, kit)
    enough(backups)
    passphrase = None if dry else new_kit_passphrase()
    # A failed USB write must leave an empty configuration folder for the next attempt.
    with tempfile.TemporaryDirectory(dir=home) as staging, ExitStack() as undo:
        stage = Path(staging)
        code, recipient = prepare_credentials(stage, kit, recover, passphrase, undo)
        conf = dict(
            backups=str(backups),
            project="daybyday-" + secrets.token_hex(8),
            hours=hours,
            recipient=recipient,
        )
        write(stage / "config.json", json.dumps(conf))
        for name in ("app", "backup", "postgres", "migrator", "config.json"):
            check(not os.path.lexists(home / name), "Installation folder changed during setup.")
            (stage / name).rename(home / name)
            undo.callback((home / name).rename, stage / name)
        undo.pop_all()
    settings(home, conf)
    return code


def prepare_credentials(home, kit, recover, passphrase, undo):
    app, backup, pg, migration = (home / part for part in ("app", "backup", "postgres", "migrator"))
    for path in (app, backup, pg, migration):
        path.mkdir()
    for name, directory in (
        ("postgres", None),
        ("dayapp", app),
        ("daybackup", backup),
        ("migrator", migration),
    ):
        password = secrets.token_hex(32)
        write(pg / name, password)
        if directory:
            write(directory / "database", password)
    if passphrase is None:
        return None, "unused"
    issue(app)
    machine = base64.b64encode(secrets.token_bytes(32))
    bootstrap = secrets.token_hex(32)
    recovery = recover if recover is not None else secrets.token_bytes(32)
    write(app / "machine", machine)
    write(app / "bootstrap.sha256", sha(bootstrap.encode()))
    write(app / "recovery.sha256", sha(recovery))
    identity, recipient = generate_identity()
    write(backup / "recipient", recipient)
    openssl("ecparam", "-name", "prime256v1", "-genkey", "-noout", "-out", backup / "sign.pem")
    public = openssl("pkey", "-in", backup / "sign.pem", "-pubout")
    for path in (app, backup):
        write(path / "verify.pem", public)
    write_kit(kit, recovery_kit.Material(recovery, identity, public), passphrase, undo)
    return bootstrap, sha(recipient)


def setup(args):
    if (HOME / "config.json").exists():
        conf = load()
        check(
            args.backups is None or str(args.backups) == conf["backups"],
            "The backup folder is already set. No changes were made.",
        )
        validate(Path(conf["backups"]))
        print("Existing installation preserved. Setup did not create or verify a recovery kit.")
        print(
            "Before vault creation, run ./daybyday setup-code to generate a new kit or replace the code only."
        )
        return
    check(
        args.kit and sys.stdin.isatty() and sys.stdout.isatty(),
        'Use a private terminal and specify a new or empty folder with --kit "$HOME/DayByDay/kit".',
    )
    validate(args.kit, private=False, exists=False, empty=True)
    docker_ready()
    build()
    create_installation(args.kit, args.backups or DEFAULT_BACKUPS, args.hours)
    check_mount()
    print(
        "After configuring browser trust, run ./daybyday up and create your vault at https://localhost:7443/."
    )


def create_installation(kit, backups, hours):
    secret = prepare(HOME, backups, kit, hours)
    show_setup_code(secret, kit)
    print("Backup verification key • SHA-256 fingerprint")
    print(sha(read(HOME / "app/verify.pem")))
    show_certificate()


def show_recovery_key(raw):
    print("Vault recovery key (copy this value into the browser)")
    print(base64.b64encode(raw).decode("ascii"))


def show_setup_code(secret, kit, *, recovery=None):
    print("Setup code (64 characters, shown once)")
    print(secret)
    if recovery is None:
        print("In a private terminal, run this command for the browser's Vault recovery key field.")
        print("./daybyday show-key --kit", shlex.quote(str(kit)))
    else:
        show_recovery_key(recovery)
    print(
        "Passphrase • Choose a new vault passphrase in the browser, separate from your kit passphrase."
    )
    print("Repeat passphrase • Enter the same vault passphrase again.")


def show_certificate():
    print(
        "Verify the local CA fingerprint and follow the browser instructions in docs/operations/README.md."
    )
    print(HOME / "app/ca.crt")
    print(openssl("x509", "-in", HOME / "app/ca.crt", "-fingerprint", "-sha256", "-noout").decode())


def build():
    # No secret exists in the Docker build context. Compose requires valid
    # substitutions even for commands that cannot mount these placeholders.
    settings(
        HOME,
        {
            "project": "daybyday-build",
            "hours": 6,
            "backups": str(DEFAULT_BACKUPS),
            "recipient": "none",
        },
    )
    compose("build", "postgres", "app", "backup")


def port_free(port=7443):
    try:
        with socket.socket() as sock:
            # A recently stopped connection can still be in TIME_WAIT.
            sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            sock.bind(("127.0.0.1", port))
            sock.listen(1)
            return True
    except OSError:
        return False


def check_database_ports():
    for port in DATABASE_PORTS:
        check(
            port_free(port),
            f"Port 127.0.0.1:{port} is unavailable for PostgreSQL. "
            "Check for another database or a temporary port forward, then retry.",
        )


def mcp_challenge(client):
    # Verify the route without credentials, cookies or redirects, even before vault setup.
    try:
        client.request("POST", "/api/mcp", body=b"{}", headers={"Content-Type": "application/json"})
        response = client.getresponse()
        return (
            response.status == 401
            and response.getheader("WWW-Authenticate") == 'Bearer realm="DayByDay"'
        )
    finally:
        client.close()


def show_app_access():
    print(
        "Open https://localhost:7443/ in your browser. Keep HTTPS and the localhost hostname.",
        flush=True,
    )
    print("The app hosts the Watchdog and the routine scheduler.", flush=True)


def report_local_mcp(home, *, required=False):
    try:
        context = ssl.create_default_context(cafile=str(home / "app/ca.crt"))
        ready = mcp_challenge(
            http.client.HTTPSConnection("localhost", 7443, timeout=2, context=context)
        )
    except (OSError, http.client.HTTPException, ValueError):
        ready = False
    if ready:
        print("Local MCP running at https://localhost:7443/api/mcp", flush=True)
    else:
        message = (
            "Could not verify local MCP. Check the local certificate and retry ./daybyday status."
        )
        if required:
            raise SystemExit(message)
        print(message, flush=True)


def session_initialized(context):
    client = http.client.HTTPSConnection("localhost", 7443, timeout=2, context=context)
    try:
        client.request("GET", "/api/session")
        response = client.getresponse()
        if response.status == 200:
            initialized = json.loads(response.read(4096)).get("initialized")
            if type(initialized) is bool:
                return initialized
        raise ValueError("Missing vault status.")
    finally:
        client.close()


def wait_for_tls(home):
    context = ssl.create_default_context(cafile=str(home / "app/ca.crt"))
    for _ in range(30):
        try:
            initialized = session_initialized(context)
        except ssl.SSLCertVerificationError:
            raise SystemExit("Unexpected certificate. Check the installation and port 7443.")
        except (OSError, http.client.HTTPException, ValueError, AttributeError):
            time.sleep(1)
            continue
        report_local_mcp(home, required=True)
        show_app_access()
        return initialized
    raise SystemExit(
        "The local app did not respond over HTTPS. Check status, the certificate and the local binding for port 7443."
    )


def tunnel_hostname(value):
    labels = value.lower().split(".")
    check(
        value.isascii()
        and len(value) <= 253
        and len(labels) >= 2
        and all(re.fullmatch(r"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?", label) for label in labels)
        and re.fullmatch(r"[a-z]{2,63}", labels[-1])
        and labels[-1]
        not in ("localhost", "local", "internal", "test", "invalid", "example", "arpa"),
        "Enter a public hostname such as mcp.example.com without a scheme, port, wildcard or path.",
    )
    return value.lower()


def validate_tunnel_token(token):
    # Catch pasted install commands, API keys and malformed connector credentials locally.
    try:
        fields = json.loads(base64.b64decode(token, validate=True)) if len(token) <= 4096 else None
        valid = (
            isinstance(fields, dict)
            and isinstance(fields["a"], str)
            and fields["a"]
            and uuid.UUID(fields["t"]).int
            and base64.b64decode(fields["s"], validate=True)
        )
    except (ValueError, AttributeError, TypeError, KeyError, RecursionError):
        valid = False
    check(valid, "Invalid Cloudflare tunnel token. Paste just the token from the named tunnel.")


def configured_tunnel(home):
    marker = home / "tunnel-hostname"
    if not marker.exists():
        return ""
    hostname = tunnel_hostname(read(marker).decode("ascii"))
    validate_tunnel_token(read(home / "tunnel-token"))
    return hostname


def check_tunnel(hostname):
    check(hostname, "Configure the MCP tunnel before checking its route.")
    client = http.client.HTTPSConnection(hostname, timeout=10, context=ssl.create_default_context())
    try:
        check(
            mcp_challenge(client),
            "Unexpected response. Check the hostname, Cloudflare routing and HTTPS policy.",
        )
    except (OSError, http.client.HTTPException):
        raise SystemExit(
            "The MCP route did not respond. Check DNS, TLS and ./daybyday tunnel status."
        ) from None
    print("The HTTPS route returned the expected DayByDay Bearer challenge. No key was sent.")


def read_hidden(prompt):
    try:
        with warnings.catch_warnings():
            warnings.simplefilter("error", getpass.GetPassWarning)
            return getpass.getpass(f"{prompt} (hidden, Ctrl+C to cancel) > ")
    except (EOFError, getpass.GetPassWarning):
        raise SystemExit("Cancelled. Use a private terminal that can hide your input.") from None


def read_tunnel_token():
    print("DayByDay runs cloudflared only in Docker Compose. Use one connector for this tunnel.")
    print("Cloudflare can see application traffic. Keep passwords and MCP keys out of this prompt.")
    token = read_hidden("Paste only the Tunnel token from your Cloudflare tunnel's Overview")
    validate_tunnel_token(token)
    return token


def save_tunnel(hostname, token):
    marker, credential = HOME / "tunnel-hostname", HOME / "tunnel-token"
    with tempfile.TemporaryDirectory(dir=HOME) as stage:
        stage = Path(stage)
        write(stage / credential.name, token)
        write(stage / marker.name, hostname)
        # Publish the enablement marker last. An interruption leaves the tunnel off.
        (HOME / "app" / "web-access.json").unlink(missing_ok=True)
        marker.unlink(missing_ok=True)
        (stage / credential.name).replace(credential)
        (stage / marker.name).replace(marker)


def show_tunnel_routes(hostname):
    print(f"Docker tunnel hostname: {hostname}")
    print(f"Web interface: https://{hostname}/ via Cloudflare Access and http://app:8082")
    if (HOME / "app" / "web-access.json").is_file():
        print("Web Access policy saved.")
    else:
        print("Web Access policy missing. See ./daybyday tunnel web --help.")
    print(f"Optional MCP client only: https://{hostname}/api/mcp via http://app:8081")


def tunnel(args):
    marker, credential = HOME / "tunnel-hostname", HOME / "tunnel-token"
    web_policy = HOME / "app" / "web-access.json"
    if args.action == "web":
        hostname = configured_tunnel(HOME)
        check(hostname, "Configure the named tunnel first.")
        validate(HOME / "app")
        team = args.team.lower()
        check(
            re.fullmatch(r"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?", team),
            "Enter only the team name before .cloudflareaccess.com.",
        )
        check(
            re.fullmatch(r"[a-fA-F0-9]{64}", args.audience),
            "Use the 64-character Application Audience (AUD) tag from Access.",
        )
        policy = dict(Hostname=hostname, Team=team, Audience=args.audience)
        with tempfile.TemporaryDirectory(dir=HOME) as staging:
            temporary = Path(staging) / web_policy.name
            write(temporary, json.dumps(policy))
            temporary.replace(web_policy)
        print(
            f"Access validation enabled for {hostname}. Route the protected site to http://app:8082."
        )
        return
    if args.action == "web-disable":
        web_policy.unlink(missing_ok=True)
        print(
            "New web requests through the tunnel are disabled. Lock the vault to end active sessions."
        )
        return
    if args.action == "check":
        return check_tunnel(configured_tunnel(HOME))
    if args.action == "status":
        hostname = configured_tunnel(HOME)
        if hostname:
            show_tunnel_routes(hostname)
        else:
            print("Docker tunnel disabled.")
        compose("ps", "--all", "tunnel", include_tunnel=True)
        return
    if args.action == "disable":
        compose("rm", "--stop", "--force", "tunnel", include_tunnel=True)
        web_policy.unlink(missing_ok=True)
        marker.unlink(missing_ok=True)
        credential.unlink(missing_ok=True)
        print(
            "Docker tunnel disabled and local token removed. Run ./daybyday down and ./daybyday up "
            "to close the private listeners if the app is running."
        )
        print("The MCP key and the route in Cloudflare remain unchanged.")
        return

    hostname = tunnel_hostname(args.hostname)
    check(
        sys.stdin.isatty() and sys.stdout.isatty(),
        "Use an interactive terminal to configure the tunnel.",
    )
    check(
        not compose(
            "ps",
            "--all",
            "--services",
            "app",
            "backup",
            "tunnel",
            include_tunnel=True,
            capture=True,
        ).strip(),
        "Run ./daybyday down before configuring or replacing the Docker tunnel.",
    )
    if marker.exists() or credential.exists():
        print("Saving a valid token replaces the previous local tunnel settings.")
    save_tunnel(hostname, read_tunnel_token())
    show_tunnel_routes(hostname)
    print("Run ./daybyday up to start the Docker connector.")


def doctor():
    print(platform.system(), platform.machine(), "Python", platform.python_version(), flush=True)
    call("openssl", "version")
    for port in (7443, *DATABASE_PORTS):
        print(
            f"Loopback port {port}",
            "available"
            if port_free(port)
            else "in use or restricted. This is normal while the app runs.",
            flush=True,
        )
    configured = (HOME / "config.json").exists()
    if configured:
        conf = load()
        validate(Path(conf["backups"]))
        enough(Path(conf["backups"]))
        openssl(
            "verify",
            "-CAfile",
            HOME / "app/ca.crt",
            "-verify_hostname",
            "localhost",
            HOME / "app/tls.crt",
        )
        print(openssl("x509", "-in", HOME / "app/tls.crt", "-enddate", "-noout").decode())
        for sub in ("app", "postgres", "migrator", "backup"):
            validate(HOME / sub)
            for item in (HOME / sub).iterdir():
                read(item)
        check(
            sha(read(HOME / "backup/recipient")) == conf["recipient"], "Backup recipient mismatch."
        )
    else:
        print("No configuration found. Check DAY_HOME or run ./setup.sh to install.", flush=True)
    docker_ready()
    if configured:
        compose("--profile", "tools", "config", "-q")
        compose("--profile", "tools", "config", "-q", isolated=True)
        check_mount()
        print("Verified the private mount and read-only access for the app.")


def show_status():
    compose("ps", "--all", include_tunnel=True)
    running = running_services()
    if "app" in running:
        show_app_access()
        report_local_mcp(HOME)
    else:
        print("Local MCP stopped with the app.", flush=True)
    verified = [json.loads(read(path))["utc"] for path in HOME.glob("verified-*")]
    print("Last local restore drill", max(verified, default="pending"))
    if "postgres" in running:
        print("Recent backup requests (ID, requested UTC, status, bytes)", flush=True)
        compose("run", "--rm", "--no-deps", "-T", "backup", "status")


def simulate_retention(args):
    ids = [json.loads(read(path))["id"] for path in HOME.glob("verified-*")]
    limits = (args.days, args.weeks, args.months)
    check(all(1 <= limit <= 3650 for limit in limits), "Use retention limits between 1 and 3650.")
    compose("run", "--rm", "--no-deps", "-T", "backup", "retention", *map(str, limits), *ids)


def request_backup():
    try:
        running = set(
            compose(
                "ps",
                "--status",
                "running",
                "--services",
                "postgres",
                "backup",
                "app",
                capture=True,
                stderr=sp.DEVNULL,
            ).split()
        )
    except sp.CalledProcessError:
        raise SystemExit(
            "Could not check backup services. Check Docker and run ./daybyday status."
        ) from None

    missing = [
        name
        for service, name in ((b"postgres", "PostgreSQL"), (b"backup", "the backup worker"))
        if service not in running
    ]
    if missing:
        start = (
            "./daybyday down then ./daybyday up"
            if running & {b"app", b"backup"}
            else "./daybyday up"
        )
        raise SystemExit(
            f"Backup requires {' and '.join(missing)} to be running. Run {start}. "
            "On first use, create your vault at https://localhost:7443 before retrying."
        )

    try:
        result = compose(
            "run", "--rm", "--no-deps", "-T", "backup", "request", capture=True, stderr=sp.DEVNULL
        ).strip()
        check(
            result, "Open https://localhost:7443 and create your vault before requesting a backup."
        )
        print(str(uuid.UUID(result.decode("ascii"))))
    except (sp.CalledProcessError, ValueError):
        raise SystemExit(
            "Could not confirm the backup request. Check PostgreSQL and recent requests "
            "with ./daybyday status before retrying."
        ) from None


def migrate(*, publish_database=False):
    check(
        not compose("ps", "--services", "app", "backup", capture=True).strip(),
        "Stop the app and backup worker with ./daybyday down before running migrations.",
    )
    try:
        compose("up", "-d", "--wait", "--no-build", "postgres", isolated=not publish_database)
    except sp.CalledProcessError:
        if publish_database:
            check_database_ports()
        raise
    compose("run", "--rm", "--no-deps", "-T", "migrate")
    compose("run", "--rm", "--no-deps", "-T", "permissions")


def maintain(home, operation, data):
    # Only the explicit rewrap/rotation process sees both secrets. Never leave a
    # machine key in the migration profile after an interrupted command.
    with tempfile.TemporaryDirectory(dir=home, prefix="maintenance-") as temporary:
        folder = Path(temporary)
        os.link(home / "migrator/database", folder / "database")
        os.link(home / "app/machine", folder / "machine")
        os.environ["DAY_MIGRATOR"] = temporary
        try:
            compose("run", "--rm", "--no-deps", "-T", "migrate", operation, data=data)
        finally:
            os.environ.pop("DAY_MIGRATOR", None)


def restore_backup(identifier, material):
    # The image already reads DAY_KIT. Supply only the two files it needs on its private tmpfs.
    # Keep the vault recovery key, the kit passphrase and the USB drive out of this service.
    script = """
        umask 077
        export DAY_KIT=/tmp/kit
        mkdir "$DAY_KIT"
        read -r identity
        read -r public
        printf %s "$identity" | base64 -d > "$DAY_KIT/identity"
        printf %s "$public" | base64 -d > "$DAY_KIT/verify.pem"
        exec python3 -IB /opt/day/backup.py restore "$1"
    """
    data = base64.b64encode(material.identity) + b"\n" + base64.b64encode(material.public) + b"\n"
    compose(
        "run",
        "--rm",
        "--no-deps",
        "-T",
        "--entrypoint",
        "sh",
        "recovery",
        "-ec",
        script,
        "sh",
        identifier,
        data=data,
    )


def confirm_promotion(args, source, identifier):
    check(
        args.new_home and args.new_kit and args.backups and sys.stdin.isatty(),
        "Promotion requires --new-home, --new-kit, --backups and an interactive terminal.",
    )
    separate(source, args.kit, args.new_home, args.new_kit, args.backups)
    for folder in (args.new_home, args.new_kit, args.backups):
        validate(folder, private=folder != args.new_kit, exists=False, empty=True)
    if (HOME / "config.json").exists():
        installed = load()
        separate(HOME, Path(installed["backups"]), args.new_home, args.new_kit, args.backups)
    print(f"Restore backup {identifier} to a new installation in {args.new_home}.")
    print("The recovered vault starts with paused routines, no second factor and no MCP key.")
    check(
        input("Enter the full backup ID shown above to confirm, or press Return to cancel > ")
        == identifier,
        "Cancelled. The backup ID was blank or did not match. No installation was created.",
    )
    print(
        "Choose a new vault passphrase of 16 to 256 characters with at least six distinct characters."
    )
    password = read_hidden("Enter the new vault passphrase")
    check(
        16 <= len(password.strip()) <= 256 and len(set(password)) >= 6,
        "Use 16 to 256 characters with at least six distinct characters.",
    )
    check(
        password == read_hidden("Repeat the new vault passphrase"),
        "The passphrases do not match.",
    )
    return password


def recovery(args, *, material=None):
    previous = None
    source = args.source
    if source is None:
        previous = load()
        source = Path(previous["backups"])
    check(
        source.is_dir(),
        "Backup folder not found. Use --from with the folder containing the .age and .json files.",
    )
    check(args.kit.is_dir(), "Use --kit with the original recovery kit folder for this backup.")
    validate(source)
    validate(args.kit, private=False)
    separate(source, args.kit)
    identifier = str(args.id)
    for ext in ("age", "json"):
        file = source / f"{identifier}.{ext}"
        check(
            file.is_file() and not file.is_symlink(),
            f"Missing or invalid {file.name}. Check the backup ID and source folder (--from).",
        )
    if material is None:
        material = open_kit(args.kit)
    print("Backup verification key • SHA-256 fingerprint", material.fingerprint)
    recovery_key = material.key
    password = None
    if args.promote:
        password = confirm_promotion(args, source, identifier)
    else:
        print(
            f"Testing backup {identifier} in a disposable database. The original vault stays unchanged."
        )
    docker_ready()
    try:
        call(
            "docker",
            "image",
            "inspect",
            "--format",
            "{{.Id}}",
            IMAGE,
            "daybyday-host:local",
            "daybyday-postgres:local",
            stderr=sp.DEVNULL,
            capture=True,
        )
    except sp.CalledProcessError:
        build()
    with compose_tempdir("day-recovery-") as tmp:
        base = Path(tmp).resolve()
        home = args.new_home if args.promote else base / "installation"
        backups = args.backups if args.promote else base / "backups"
        kit = args.new_kit if args.promote else base / "kit"
        prepare(home, backups, kit, 6, recover=material.recovery, dry=args.dry_run)
        write(home / "restoring", identifier)
        os.environ["DAY_SOURCE"] = str(source)
        try:
            migrate()
            restore_backup(identifier, material)
            compose(
                "run",
                "--rm",
                "--no-deps",
                "-T",
                "migrate",
                "--verify-kit",
                data=recovery_key + b"\n",
            )
            if args.promote:
                maintain(home, "--recover-kit", recovery_key + b"\n" + password.encode() + b"\n")
                (home / "restoring").unlink()
                print(
                    "New backup verification key • SHA-256 fingerprint",
                    sha(read(home / "app/verify.pem")),
                )
                print(
                    "Set DAY_HOME to the --new-home folder, "
                    "configure browser trust and run ./daybyday up."
                )
            print("Restore and vault unlock verified.")
        finally:
            if args.promote:
                compose("down")
            else:
                # Unique project generated above. Never target the live volume.
                compose("down", "--volumes")
    if previous:
        write(
            HOME / ("verified-" + secrets.token_hex(8)),
            json.dumps({"id": identifier, "utc": datetime.now(timezone.utc).isoformat()}),
        )


def rotate(kit):
    check(sys.stdin.isatty(), "Run ./daybyday rotate-key in a private interactive terminal.")
    material = open_kit(kit)
    verify_recovery_key(material.recovery)
    docker_ready()

    def running(service):
        return compose("ps", "--status", "running", "--services", service, capture=True).strip()

    def require_stopped():
        check(
            not running("app"),
            "Stop the installation with ./daybyday down before rotating the key.",
        )

    require_stopped()
    database_was_running = bool(running("postgres"))
    try:
        print(
            "Creating and testing a fresh backup before asking for your current vault passphrase.",
            flush=True,
        )
        compose("up", "-d", "--wait", "--no-build", "postgres", isolated=True)
        result = compose("run", "--rm", "--no-deps", "-T", "backup", "fresh", capture=True)
        identifier = uuid.UUID(result.decode().strip())
        print("Pre-rotation backup", identifier)
        recovery(
            argparse.Namespace(id=identifier, source=None, kit=kit, promote=False, dry_run=True),
            material=material,
        )
        load()
        require_stopped()
        print(
            "Rotation re-encrypts your data and revokes the MCP key. Your passphrase and recovery kit stay the same."
        )
        phrase = read_hidden("Enter your current vault passphrase to authorize rotation")
        recovery_key = material.key
        maintain(
            HOME,
            "--rotate-key",
            str(identifier).encode() + b"\n" + phrase.encode() + b"\n" + recovery_key + b"\n",
        )
        print("Data key rotated. Run ./daybyday up, unlock the vault and run ./daybyday backup.")
    finally:
        load()
        if not database_was_running and not running("app"):
            compose("stop", "postgres")


def up(conf):
    hostname = configured_tunnel(HOME)
    validate(Path(conf["backups"]))
    check_mount()
    migrate(publish_database=True)
    os.environ["DAY_MCP_HOSTNAME"] = hostname
    compose("up", "-d", "--no-build", "app", "backup", include_tunnel=bool(hostname))
    initialized = wait_for_tls(HOME)
    print(
        "PostgreSQL is available on 127.0.0.1 at ports 5432 and 15432. Database daybyday, user dayapp."
    )
    if hostname:
        try:
            compose(
                "up",
                "-d",
                "--no-build",
                "--no-deps",
                "--wait",
                "--wait-timeout",
                "75",
                "tunnel",
                include_tunnel=True,
            )
        except sp.CalledProcessError:
            raise SystemExit(
                "The local app is running. Check the connector with ./daybyday tunnel status "
                "and the route in Cloudflare."
            ) from None
        print("Cloudflare connector ready in Docker Compose.")
        show_tunnel_routes(hostname)
    return initialized


def confirm(question):
    while True:
        answer = input(question + " [y/N] ").strip().lower()
        if answer in ("y", "yes"):
            return True
        if answer in ("", "n", "no"):
            return False
        print("Type y for yes or n for no. Press Return to choose no.")


def prepare_docker():
    # Validate the endpoint before contacting a daemon, including during first launch.
    original = {key: os.environ.get(key) for key in ("DOCKER_HOST", "DOCKER_CONTEXT")}
    local_docker()
    try:
        call("docker", "info", "--format", "{{.ServerVersion}}", capture=True, stderr=sp.DEVNULL)
    except sp.CalledProcessError:
        endpoint = os.environ["DOCKER_HOST"]
        if platform.system() == "Darwin" and confirm("Open Docker Desktop?"):
            call("open", "-a", "Docker")
            input("Finish Docker Desktop setup and press Return when Docker is running. ")
            # First launch can select a new local context.
            for name, value in original.items():
                if value is None:
                    os.environ.pop(name, None)
                else:
                    os.environ[name] = value
        elif (
            platform.system() == "Linux"
            and endpoint in ("unix:///var/run/docker.sock", "unix:///run/docker.sock")
            and not Path(endpoint[7:]).exists()
            and shutil.which("systemctl")
            and confirm("Start Docker Engine with sudo systemctl start docker?")
        ):
            call("sudo", "systemctl", "start", "docker")
        else:
            raise SystemExit(
                "Start your local Docker service and verify that docker info works without sudo. "
                "See docs/operations/README.md for Docker access."
            ) from None
    try:
        docker_ready()
    except sp.CalledProcessError:
        raise SystemExit(
            "Docker is unavailable. Check docker info as your own account and rerun ./setup.sh."
        ) from None


def ask_folder(label, default, *others, private=True):
    while True:
        entry = input(f"{label} [{default}] ").strip()
        try:
            folder = Path(entry).expanduser() if entry else default
            validate(folder, private=private, exists=False, empty=True)
            separate(folder, *others)
            return folder
        except SystemExit as error:
            print(error)
        except (RuntimeError, OSError, ValueError):
            print("Enter a valid absolute path or a path starting with ~/.")


def default_data_folder():
    base = DEFAULT_BACKUPS.parent
    if base.exists() and base.samefile(REPO):
        base = Path.home() / "DayByDay Data"
    return base


def installation_options():
    validate(HOME, exists=False, empty=True)
    print(
        "First installation • Enter folder paths only. Use an absolute path or ~/ without shell quotes."
    )
    print("Choose separate, new or empty folders. Press Return to accept each suggested path.")
    print(
        "The kit file is encrypted. Choose a folder on this computer or a USB drive, even an unencrypted drive."
    )
    base = default_data_folder()
    kit = ask_folder("Recovery kit folder (new or empty)", base / "kit", HOME, private=False)
    backups = ask_folder("Encrypted backup folder (new or empty)", base / "backups", HOME, kit)
    while True:
        value = input("Hours between automatic backups, 1 to 168 [6] ").strip() or "6"
        if value.isdecimal() and len(value) <= 3 and 1 <= int(value) <= 168:
            return kit, backups, int(value)
        print("Enter a whole number from 1 to 168.")


def running_services():
    return set(
        compose("ps", "--status", "running", "--services", include_tunnel=True, capture=True)
        .decode()
        .split()
    )


def database_volume_exists(project):
    names = call(
        "docker",
        "volume",
        "ls",
        "--filter",
        f"label=com.docker.compose.project={project}",
        "--format",
        "{{.Name}}",
        capture=True,
    )
    return f"{project}_pgdata" in names.decode().splitlines()


def check_recovery_key(kit):
    check(
        kit.is_absolute(),
        "Enter the absolute path to the existing kit folder. Never paste a recovery key here.",
    )
    check(
        not kit.is_file(),
        "You selected a file. Use the containing folder as --kit and leave off the filename.",
    )
    check(kit.is_dir(), "Recovery kit folder not found.")
    separate(HOME, kit)
    raw = open_kit(kit, key_only=True)
    verify_recovery_key(raw)
    return raw


def verify_recovery_key(raw):
    validate(HOME / "app")
    check(
        len(raw) == 32
        and secrets.compare_digest(sha(raw).encode(), read(HOME / "app/recovery.sha256")),
        "The recovery key does not match this installation.",
    )


def select_kit(kit):
    print("Select the existing kit folder. Encrypted kits require their kit passphrase.")
    print("Enter the key contents only in the browser.")
    if kit is None:
        check(
            sys.stdin.isatty() and sys.stdout.isatty(),
            'Use an interactive terminal or supply the folder with --kit "$HOME/DayByDay/kit".',
        )
        default = default_data_folder() / "kit"
        print(
            "Enter an absolute path or ~/ without shell quotes. Return uses the suggested folder. Ctrl+C cancels."
        )
        while True:
            entry = input(f"Recovery kit folder (existing) [{default}] ").strip()
            try:
                kit = Path(entry).expanduser() if entry else default
                raw = check_recovery_key(kit)
                break
            except SystemExit as error:
                print(error)
            except (RuntimeError, OSError, ValueError):
                print("Could not read the kit. Check the folder path and file permissions.")
    else:
        raw = check_recovery_key(kit)
    print("Verified the vault recovery key in", kit)
    return kit, raw


def require_uninitialized():
    try:
        context = ssl.create_default_context(cafile=str(HOME / "app/ca.crt"))
        initialized = session_initialized(context)
    except (OSError, http.client.HTTPException, ValueError, AttributeError):
        raise SystemExit(
            "Could not verify the vault over local HTTPS. Check ./daybyday status "
            "and the certificate."
        ) from None
    check(
        initialized is False,
        "A vault already exists. Unlock it with your passphrase. No setup code was changed.",
    )


@contextmanager
def setup_lock():
    # Lock the directory because replacing config.json changes its inode.
    fd = os.open(HOME, os.O_RDONLY | os.O_DIRECTORY)
    try:
        fcntl.flock(fd, fcntl.LOCK_EX)
        yield
    finally:
        os.close(fd)


def refresh_backup_worker(conf):
    settings(HOME, conf)
    compose("up", "-d", "--no-deps", "--no-build", "--force-recreate", "--wait", "backup")


def activate_new_kit(kit, conf):
    app = HOME / "app"
    backup = HOME / "backup"
    public = read(app / "verify.pem")
    check(public == read(backup / "verify.pem"), "Backup verification keys do not match.")
    identity, recipient = generate_identity()
    recovery = secrets.token_bytes(32)
    code = secrets.token_hex(32)
    updated = {**conf, "recipient": sha(recipient)}
    require_uninitialized()
    passphrase = new_kit_passphrase()
    make_dir(kit, private=False)
    separate(HOME, Path(conf["backups"]), kit)
    with tempfile.TemporaryDirectory(dir=HOME) as stage, ExitStack() as worker, ExitStack() as undo:
        stage = Path(stage)
        write_kit(kit, recovery_kit.Material(recovery, identity, public), passphrase, undo)

        def replace(path, value):
            original = stage / path.name
            write(original, read(path))
            pending = stage / "pending"
            write(pending, value)
            pending.replace(path)
            undo.callback(original.replace, path)

        # Block new registrations with an undisclosed code and drain requests that read the old one.
        replace(app / "bootstrap.sha256", sha(code.encode()))
        compose("restart", "--no-deps", "app")
        check(wait_for_tls(HOME) is False, "A vault already exists. Cancelling kit generation.")

        # On failure the file changes unwind before the worker reloads the previous recipient.
        replace(backup / "recipient", recipient)
        replace(HOME / "config.json", json.dumps(updated))
        worker.callback(refresh_backup_worker, conf)
        refresh_backup_worker(updated)
        require_uninitialized()
        replace(app / "recovery.sha256", sha(recovery))
        undo.pop_all()
        worker.pop_all()
    return code, recovery


def offer_new_kit(kit=None, *, show_key=False):
    conf = load()
    backups = Path(conf["backups"])
    if kit is None:
        kit = ask_folder(
            "New recovery kit folder (new or empty)",
            default_data_folder() / "kit",
            HOME,
            backups,
            private=False,
        )
    validate(kit, private=False, exists=False, empty=True)
    separate(HOME, backups, kit)
    print("New recovery kit folder", kit)
    print("The previous key and setup code will no longer work for registration.")
    print(
        "DayByDay will briefly restart the app and recreate the backup worker with a new backup identity."
    )
    if not confirm("Generate a new recovery kit and setup code?"):
        print("Recovery key and setup code unchanged.")
        return
    local_docker()
    with setup_lock():
        check(load() == conf, "The installation changed. Run ./daybyday setup-code again.")
        check(
            {"app", "backup", "postgres"} <= running_services(),
            "Start the local services before generating a new kit. Check ./daybyday status.",
        )
        validate(HOME / "app")
        validate(HOME / "backup")
        code, raw = activate_new_kit(kit, conf)
    show_setup_code(code, kit, recovery=raw if show_key else None)
    print("Backup verification key • SHA-256 fingerprint")
    print(sha(read(HOME / "app/verify.pem")))


def offer_setup_code(kit=None, new_kit=None, *, show_key=False):
    check(
        sys.stdin.isatty() and sys.stdout.isatty(),
        "Use a private interactive terminal for setup codes.",
    )
    if show_key:
        print(
            "After confirmation, this terminal will display both the new setup code and the vault recovery key."
        )
    if kit is None and new_kit is None:
        print("Vault setup")
        print("  0  Keep the current recovery key and setup code")
        print("  1  Use an existing recovery key and generate a new setup code")
        print("  2  Generate a new recovery kit and setup code")
        while True:
            choice = input("Choose a setup option [0] ").strip() or "0"
            if choice == "0":
                print("Recovery key and setup code unchanged.")
                return
            if choice == "1":
                break
            if choice == "2":
                return offer_new_kit(show_key=show_key)
            print("Enter 0, 1 or 2.")
    if new_kit is not None:
        return offer_new_kit(new_kit, show_key=show_key)
    try:
        kit, raw = select_kit(kit)
    except SystemExit as error:
        raise SystemExit(
            f"{error}\nSetup code unchanged. For a new kit, run ./daybyday setup-code --new-kit FOLDER."
        ) from None
    print("The previous setup code will stop working. Your recovery key will stay the same.")
    if not confirm("Generate a replacement setup code?"):
        print("Keeping the original setup code.")
        return
    # Serialize local replacements. The app reads this digest on each registration attempt.
    with setup_lock(), tempfile.TemporaryDirectory(dir=HOME) as tmp:
        secret = secrets.token_hex(32)
        staged = Path(tmp) / "bootstrap.sha256"
        write(staged, sha(secret.encode()))
        verify_recovery_key(raw)
        require_uninitialized()
        staged.replace(HOME / "app/bootstrap.sha256")
    show_setup_code(secret, kit, recovery=raw if show_key else None)


def show_launch_result(initialized, *, existing):
    missing = {"postgres", "app", "backup"} - running_services()
    check(
        not missing,
        "Some services stopped during startup. Run ./daybyday status and ./daybyday doctor.",
    )
    if initialized is False:
        if existing:
            offer_setup_code()
        print(
            "Create your vault with your saved setup code, the recovery key from ./daybyday show-key and a new vault passphrase."
        )
        print(
            "Save the MCP key when the app shows it. It grants daily status only and has no automatic expiry."
        )
    else:
        print("Your vault already exists. Use your passphrase to unlock it in the browser.")
    print("Use ./daybyday status to check services and ./daybyday down to stop them.")


def guided_start(*, cloudflare=False):
    check(
        sys.stdin.isatty() and sys.stdout.isatty(), "Use a private interactive terminal for setup."
    )
    existing = (HOME / "config.json").exists()
    conf = load() if existing else None
    hostname = configured_tunnel(HOME) if existing else ""
    prepare_docker()
    running = running_services() if existing else set()
    if "app" not in running:
        check(port_free(), "Port 7443 is in use. Free it before running ./setup.sh.")
    if "postgres" not in running:
        check_database_ports()
    print("Configuration folder", HOME)
    print("For [y/N] questions, type y to approve or press Return for no.")
    if existing:
        validate(Path(conf["backups"]))
        volume_exists = database_volume_exists(conf["project"])
        if not volume_exists:
            print(
                "The database volume is missing in this Docker context. If you already created a vault, "
                "check the Docker context or follow docs/operations/recovery.md."
            )
            check(
                not running
                and input(
                    "Only for an unfinished first installation, type INITIALIZE to create "
                    "an empty database. "
                )
                == "INITIALIZE",
                "No database was created.",
            )
        print("Using the existing installation.")
        if hostname:
            print(f"Docker Compose will reconnect the saved Cloudflare tunnel at {hostname}.")
        print(
            "A release can apply migrations. Verify a recent backup before upgrading an existing vault."
        )
        if "app" in running:
            print("Answer no to skip deployment and check the running app for vault setup options.")
        if running and not confirm("Publish this release and restart the running services?"):
            check(
                "app" in running, "Services left unchanged. Run ./daybyday status to inspect them."
            )
            print("Keeping the running version.")
            return show_launch_result(wait_for_tls(HOME), existing=True)
        if not running:
            check(
                confirm("Publish and start this release?"), "Setup cancelled. No services started."
            )
    else:
        options = installation_options()

    new_tunnel = None
    if cloudflare and not hostname:
        name = tunnel_hostname(input("Public hostname for the Docker tunnel > ").strip())
        new_tunnel = (name, read_tunnel_token())

    print(
        "Downloading dependencies, publishing .NET in Release and preparing the production web app...",
        flush=True,
    )
    try:
        build()
    except sp.CalledProcessError:
        raise SystemExit(
            "Release preparation failed. Check Docker, network access and disk space, "
            "then rerun ./setup.sh. No services were stopped."
        ) from None
    if existing:
        # build() uses a separate Compose project. Restore the selected installation before any service change.
        check(
            load() == conf
            and configured_tunnel(HOME) == hostname
            and running_services() == running
            and database_volume_exists(conf["project"]) == volume_exists,
            "The installation changed during publication. Check ./daybyday status and rerun ./setup.sh.",
        )
        show_certificate()
        if running:
            compose("down", include_tunnel=True)
    else:
        create_installation(*options)
        input("Press Return to start DayByDay. ")
        conf = load()
    if new_tunnel:
        save_tunnel(*new_tunnel)
    print(
        "Checking mounts, applying EF Core migrations and starting the production services...",
        flush=True,
    )
    show_launch_result(up(conf), existing=existing)


BACKUP_ID_HELP = "Backup UUID from ./daybyday status"
EXISTING_KIT_HELP = (
    "Absolute path to the existing recovery kit folder. Enter the kit passphrase when prompted."
)
NEW_KIT_HELP = "New or empty folder for the encrypted recovery.dby file on a local or USB drive."


def command_parser():
    parser = argparse.ArgumentParser(
        prog="./daybyday",
        description="Manage your local DayByDay installation. Run ./setup.sh for guided setup.",
        epilog="Run ./daybyday COMMAND --help for inputs and prerequisites. Use DAY_HOME to select an installation.",
    )
    commands = parser.add_subparsers(dest="command", required=True)

    def command(name, summary, *, group=commands, details=None):
        return group.add_parser(name, help=summary, description=summary, epilog=details)

    command(
        "doctor",
        "Check host tools, Docker and local HTTPS and PostgreSQL ports. Check certificates and storage after setup.",
    )
    command(
        "start", "Run guided production setup and launch. Use ./setup.sh to check host tools first."
    ).add_argument(
        "--cloudflare",
        action="store_true",
        help="Configure a named tunnel in Docker Compose if missing.",
    )
    command("build", "Build Release images without starting or restarting services.")
    command("migrate", "Apply EF migrations and grants. Stop the app and backup worker first.")
    command(
        "up", "Start the installed release, including migrations and any configured Docker tunnel."
    )
    command(
        "down", "Stop services and remove containers. Keep the database, configuration and backups."
    )
    command(
        "status", "Show service state, browser URL, MCP availability and recent backup requests."
    )
    command("lock", "Queue a vault lock in PostgreSQL for the Watchdog to process.")
    command(
        "backup",
        "Queue an encrypted backup and print its request ID.",
        details="Requires a vault, PostgreSQL and the backup worker. Run ./daybyday status to check completion.",
    )
    command(
        "renew",
        "Replace the local HTTPS certificate and CA after confirmation.",
        details="Stop services first. Update browser trust after renewal and start the app again.",
    )
    add_tunnel_commands(command)
    retention = command("retention", "Simulate backup retention without deleting files.")
    for label, default in (("days", 7), ("weeks", 4), ("months", 6)):
        retention.add_argument(
            "--" + label, type=int, default=default, help=f"1 to 3650, default {default}"
        )
    command("verify", "Verify a local backup and its signed manifest.").add_argument(
        "id", type=uuid.UUID, help=BACKUP_ID_HELP
    )
    add_kit_commands(command)
    add_installation_commands(command)
    return parser


def add_tunnel_commands(command):
    actions = command("tunnel", "Manage the optional Cloudflare tunnel.").add_subparsers(
        dest="action", required=True
    )
    command(
        "configure", "Save a named tunnel. Enter its token at the hidden prompt.", group=actions
    ).add_argument("--hostname", required=True, help="Public DNS name only, e.g. mcp.example.com")
    command("status", "Show the web route, MCP address and Docker connector state.", group=actions)
    command("check", "Check the public MCP route without sending an MCP key.", group=actions)
    web = command(
        "web",
        "Require a Cloudflare Access application token on the private web listener.",
        group=actions,
    )
    web.add_argument("--team", required=True, help="Team name without .cloudflareaccess.com")
    web.add_argument(
        "--audience", required=True, help="Access application AUD tag, never a tunnel token."
    )
    command(
        "web-disable", "Disable access to the web interface through the connector.", group=actions
    )
    command(
        "disable",
        "Stop the local connector and remove its saved token and hostname.",
        group=actions,
    )


def add_kit_commands(command):
    command(
        "show-key",
        "Show the verified recovery key for vault creation in a private terminal.",
        details="Omit --kit to choose a folder interactively.",
    ).add_argument("--kit", type=Path, metavar="FOLDER", help=EXISTING_KIT_HELP)
    encrypt = command(
        "encrypt-kit",
        "Save an encrypted copy of an existing kit without replacing its keys.",
        details="The original files remain unchanged. Use a separate destination.",
    )
    encrypt.add_argument("--kit", type=Path, required=True, help=EXISTING_KIT_HELP)
    encrypt.add_argument("--new-kit", type=Path, required=True, help=NEW_KIT_HELP)
    export = command(
        "export-verification",
        "Export only the public backup verification files for OneDrive downloads.",
    )
    export.add_argument("--kit", type=Path, required=True, help=EXISTING_KIT_HELP)
    export.add_argument(
        "--out", type=Path, required=True, help="New or empty folder for the public files."
    )
    command(
        "check-key",
        "Verify the vault recovery key offline without displaying it.",
        details="Omit --kit to choose a folder interactively.",
    ).add_argument("--kit", type=Path, metavar="FOLDER", help=EXISTING_KIT_HELP)
    codes = command(
        "setup-code",
        "Generate a new setup code with an existing or new recovery kit.",
        details="Requires a running app with no vault. A new code invalidates the previous code. "
        "Omit --kit and --new-kit for the interactive menu.",
    )
    codes.add_argument(
        "--show-key",
        action="store_true",
        help="Show the vault recovery key alongside the new setup code in a private terminal.",
    )
    destination = codes.add_mutually_exclusive_group()
    destination.add_argument("--kit", type=Path, metavar="FOLDER", help=EXISTING_KIT_HELP)
    destination.add_argument("--new-kit", type=Path, metavar="FOLDER", help=NEW_KIT_HELP)
    command(
        "rotate-key",
        "Rotate the data key offline using your kit and current passphrase. Stop the app first.",
    ).add_argument("--kit", type=Path, required=True, help=EXISTING_KIT_HELP)


def add_installation_commands(command):
    start = command(
        "setup",
        "Prepare a new installation in a private terminal. Leave services stopped.",
        details="New installations require --kit. For existing installations use check-key or setup-code.",
    )
    start.add_argument("--kit", type=Path, metavar="FOLDER", help=NEW_KIT_HELP)
    start.add_argument(
        "--backups", type=Path, help="New or empty backup folder. Defaults to ~/DayByDay/backups."
    )
    start.add_argument(
        "--hours", type=int, default=6, help="Hours between backups, 1 to 168. Default 6."
    )
    restore = command(
        "restore",
        "Verify a backup in isolation or recover it into a new installation.",
        details="Promotion requires --new-home, --new-kit and --backups in separate new or empty folders.",
    )
    mode = restore.add_mutually_exclusive_group(required=True)
    mode.add_argument(
        "--dry-run", action="store_true", help="Use a disposable database to test recovery."
    )
    mode.add_argument(
        "--promote", action="store_true", help="Confirm the backup ID and choose a new passphrase."
    )
    restore.add_argument("id", type=uuid.UUID, help=BACKUP_ID_HELP)
    restore.add_argument("--kit", type=Path, required=True, help=EXISTING_KIT_HELP)
    restore.add_argument(
        "--from",
        dest="source",
        type=Path,
        help="Source backup folder if different from this installation.",
    )
    restore.add_argument("--new-home", type=Path, help="New configuration folder for promotion.")
    restore.add_argument("--new-kit", type=Path, help=NEW_KIT_HELP)
    restore.add_argument("--backups", type=Path, help="New backup folder for promotion.")


def main():
    os.umask(0o077)
    check(os.getuid() != 0, "Run as a local, non-root user.")
    args = command_parser().parse_args()
    cmd = args.command
    if cmd == "start":
        return guided_start(cloudflare=args.cloudflare)
    if cmd == "build":
        docker_ready()
        return build()
    if cmd == "doctor":
        return doctor()
    if cmd == "setup":
        return setup(args)
    if cmd == "restore":
        return recovery(args)
    if cmd in ("encrypt-kit", "export-verification"):
        return copy_kit(args)
    return run_installed_command(args)


def run_installed_command(args):
    cmd = args.command
    allow_incomplete = cmd in ("status", "down") or (cmd == "tunnel" and args.action != "configure")
    conf = load(incomplete=allow_incomplete)
    if cmd == "show-key":
        check(
            sys.stdin.isatty() and sys.stdout.isatty(),
            "Use a private interactive terminal to display the recovery key.",
        )
        _, raw = select_kit(args.kit)
        show_recovery_key(raw)
        return
    if cmd == "check-key":
        select_kit(args.kit)
        return
    if cmd == "setup-code":
        require_uninitialized()
        return offer_setup_code(args.kit, args.new_kit, show_key=args.show_key)

    local_docker()
    return run_service_command(args, conf)


def run_service_command(args, conf):
    cmd = args.command
    if cmd == "tunnel":
        return tunnel(args)
    if cmd == "migrate":
        return migrate()
    if cmd == "up":
        return up(conf)
    if cmd == "down":
        compose("down", include_tunnel=True)
        print(
            "Services stopped. Your database and backups are preserved. Run ./daybyday up to start again."
        )
    elif cmd == "status":
        show_status()
    elif cmd == "lock":
        compose("run", "--rm", "--no-deps", "-T", "recovery", "lock")
        print(
            "Lock request queued. The Watchdog applies it on its next check while the app is running."
        )
    elif cmd == "rotate-key":
        rotate(args.kit)
    elif cmd == "renew":
        renew_certificate()
    elif cmd == "retention":
        simulate_retention(args)
    elif cmd == "verify":
        compose("run", "--rm", "--no-deps", "-T", "backup", "verify", str(args.id))
    elif cmd == "backup":
        request_backup()


if __name__ == "__main__":
    try:
        main()
    except (EOFError, KeyboardInterrupt):
        sys.exit("Command interrupted.")
    except sp.CalledProcessError:
        sys.exit("Command interrupted. Check Docker, certificates and permissions.")
    except (OSError, ValueError, KeyError, TypeError):
        sys.exit("Read or configuration error. Check paths and permissions.")
