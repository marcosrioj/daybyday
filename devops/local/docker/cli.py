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
import shutil
import socket
import ssl
import subprocess as sp
import sys
import tempfile
import time
import uuid
import warnings
from datetime import datetime, timezone
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
HOME = Path(os.getenv("DAY_HOME", Path.home() / ".local/share/daybyday"))
DEFAULT_BACKUPS = Path.home() / "DayByDay/backups"
IMAGE = "daybyday-backup:local"


def check(condition, message):
    if not condition:
        raise SystemExit(message)


def call(*args, data=None, capture=False, **options):
    return sp.run(args, input=data, check=True,
                  stdout=sp.PIPE if capture else None,
                  env={**os.environ, "COMPOSE_DISABLE_ENV_FILE": "1",
                       "COMPOSE_PARALLEL_LIMIT": "2"}, **options).stdout


def contains(directory, path):
    # Existing directories can have multiple spellings on case-insensitive volumes.
    return path.is_relative_to(directory) or (directory.exists() and any(
        part.exists() and part.samefile(directory) for part in (path, *path.parents)))


def validate(path, *, private=True, exists=True, empty=False):
    check(path.is_absolute() and path == path.resolve() and not contains(REPO, path)
          and not contains(path, REPO) and not any(ord(c) < 32 for c in str(path)),
          "Use a canonical absolute path outside the repository with no symbolic links.")
    for part in path.parts:
        check(not part.lower().startswith(("onedrive", "dropbox", "google drive",
                                           "googledrive", "icloud", "mobile documents")),
              "Choose a folder that does not sync with an external service.")
    if exists or path.exists():
        check(path.is_dir(), "Missing or invalid folder.")
        if private:
            check(path.stat().st_uid == os.getuid() and path.stat().st_mode & 0o777 == 0o700,
                  "You must own the private folder and set its permissions to 0700.")
        if empty:
            check(not any(path.iterdir()), "Choose a new or empty folder.")


def make_dir(path):
    validate(path, exists=False, empty=True)
    path.mkdir(parents=True, mode=0o700, exist_ok=True)
    validate(path)


def separate(*paths):
    for index, path in enumerate(paths):
        for other in paths[index + 1:]:
            check(not contains(other, path) and not contains(path, other),
                  "Use separate, non-nested folders for the configuration, backups and recovery kit.")


def write(path, data):
    with path.open("xb") as file:
        file.write(data.encode() if isinstance(data, str) else data)
        file.flush()
        os.fsync(file.fileno())


def read(path):
    check(path.is_file() and not path.is_symlink() and path.stat().st_uid == os.getuid()
          and path.stat().st_mode & 0o777 == 0o600,
          f"Missing or invalid private file ({path.name}).")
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
        openssl("req", "-new", "-x509", "-nodes", "-newkey", "rsa:3072",
                "-subj", "/CN=DayByDay Local " + secrets.token_hex(6), "-days", "365",
                "-addext", "basicConstraints=critical,CA:TRUE,pathlen:0",
                "-addext", "keyUsage=critical,keyCertSign,cRLSign",
                "-keyout", ca, "-out", tmp / "ca.crt")
        openssl("req", "-new", "-nodes", "-newkey", "rsa:2048",
                "-subj", "/CN=localhost", "-keyout", tmp / "tls.key", "-out", csr)
        write(ext, "basicConstraints=critical,CA:FALSE\nextendedKeyUsage=serverAuth\n"
                   "subjectAltName=DNS:localhost,IP:127.0.0.1\n")
        openssl("x509", "-req", "-in", csr, "-CA", tmp / "ca.crt", "-CAkey", ca,
                "-CAcreateserial", "-days", "180", "-extfile", ext, "-out", tmp / "tls.crt")
        openssl("verify", "-CAfile", tmp / "ca.crt", "-verify_hostname", "localhost", tmp / "tls.crt")
        for name in ("tls.key", "tls.crt", "ca.crt"):
            (tmp / name).replace(app / name)


def generate_identity():
    generator = ("docker", "run", "--rm", "--pull", "never", "--network", "none",
                 "--read-only", "--log-driver", "none",
                 "--cap-drop", "ALL", "--security-opt", "no-new-privileges",
                 "--entrypoint", "age-keygen", "-i", IMAGE)
    secret = call(*generator, capture=True, stderr=sp.DEVNULL)
    recipient = call(*generator, "-y", capture=True, data=secret).strip()
    return secret, recipient


def settings(home, conf):
    os.environ.update(DAY_HOME=str(home), DAY_BACKUPS=conf["backups"], DAY_HOURS=str(conf["hours"]),
                      DAY_PROJECT=conf["project"], DAY_UID=str(os.getuid()),
                      DAY_GID=str(os.getgid()), DAY_RECIPIENT_ID=conf["recipient"], DAY_MCP_HOSTNAME="")
    os.environ.pop("COMPOSE_PROFILES", None)
    os.environ.pop("DAY_SOURCE", None)
    os.environ.pop("DAY_IDENTITY", None)
    os.environ.pop("DAY_PUBLIC", None)
    os.environ.pop("DAY_MIGRATOR", None)


def compose(*args, include_tunnel=False, **options):
    overlay = ("-f", HERE / "compose.tunnel.yml", "--profile", "tunnel") if include_tunnel else ()
    return call("docker", "compose", "--env-file", "/dev/null",
                "--project-name", os.environ["DAY_PROJECT"],
                "-f", HERE / "compose.yml", *overlay, *args, **options)


def compose_tempdir(prefix):
    # Docker Desktop may not share the host's /tmp with the containers.
    return tempfile.TemporaryDirectory(prefix=prefix, dir=os.getenv("TMPDIR") or Path.home())


def load(home=HOME, *, incomplete=False):
    validate(home)
    conf = json.loads(read(home / "config.json"))
    check(re.fullmatch("daybyday-[a-f0-9]{16}", conf["project"]), "Invalid local project.")
    check(1 <= conf["hours"] <= 168, "Invalid backup interval.")
    if not incomplete:
        check(not (home / "restoring").exists(), "Recovery is incomplete. Do not start this installation.")
    settings(home, conf)
    return conf


def local_docker():
    # Pin the selected Unix socket for all later commands, even if another
    # terminal changes the active Docker context during a recovery.
    endpoint = os.getenv("DOCKER_HOST")
    if not endpoint or os.getenv("DOCKER_CONTEXT"):
        endpoint = call("docker", "context", "inspect", "--format", "{{.Endpoints.docker.Host}}",
                        capture=True).decode().strip()
    check(endpoint.startswith("unix:///") and not any(ord(c) < 32 for c in endpoint),
          "Use a local Docker daemon over a Unix socket. Remote contexts are blocked.")
    os.environ.pop("DOCKER_CONTEXT", None)
    os.environ["DOCKER_HOST"] = endpoint
    os.environ.pop("BUILDX_BUILDER", None)


def docker_ready():
    local_docker()
    check(os.getuid() != 0, "Run as a local, non-root user.")
    check(platform.machine().lower() in ("arm64", "aarch64", "amd64", "x86_64"),
          "Unsupported architecture.")
    call("docker", "compose", "version")
    info = json.loads(call("docker", "info", "--format", "{{json .SecurityOptions}}", capture=True))
    check(not any("rootless" in item for item in info),
          "Rootless UID mapping has not been validated. Keep permissions private. Use Docker Desktop "
          "or Docker Engine with a matching UID.")
    version = call("docker", "version", "--format", "{{.Server.Version}} {{.Server.Arch}}", capture=True)
    print(version.decode().strip())
    check(int(version.split(b".")[0]) >= 28, "Use Docker Engine 28 or later.")


def enough(path):
    free = shutil.disk_usage(path).free
    print(f"Free space in the backup folder is {free // (1024**2)} MiB")
    check(free > 64 * 1024**2, "Insufficient disk space.")


def check_mount():
    # Only the backup service creates a probe. The application must see
    # precisely its bytes on a read-only bind under the configured uid.
    marker = ".probe-" + secrets.token_hex(8)
    probe = ("run", "--no-deps", "--rm", "-T")
    try:
        compose(*probe, "--entrypoint", "sh", "backup", "-c",
                'umask 077; printf probe > "/backups/$1"', "sh", marker)
        compose(*probe, "--entrypoint", "sh", "app", "-c",
                'test "$(cat "/backups/$1")" = probe && ! test -w /backups '
                '&& test -r /run/day/database && test -r /run/day/tls.key', "sh", marker)
    finally:
        compose(*probe, "--entrypoint", "sh", "backup", "-c",
                'rm -f "/backups/$1"', "sh", marker)


def prepare(home, backups, kit, hours, *, recover=None, dry=False):
    separate(home, backups, kit)
    for directory in (home, backups, kit):
        validate(directory, exists=False, empty=True)
    check(1 <= hours <= 168, "Choose a backup interval between 1 and 168 hours.")
    for directory in (home, backups, kit):
        make_dir(directory)
    # Recheck file identities before writing any keys into newly created folders.
    separate(home, backups, kit)
    enough(backups)
    app, backup, pg, migration = (home / part for part in ("app", "backup", "postgres", "migrator"))
    for path in (app, backup, pg, migration):
        path.mkdir()
    for name, directory in (("postgres", None), ("dayapp", app),
                            ("daybackup", backup), ("migrator", migration)):
        password = secrets.token_hex(32)
        write(pg / name, password)
        if directory:
            write(directory / "database", password)
    if dry:
        conf = dict(backups=str(backups), project="daybyday-" + secrets.token_hex(8),
                    hours=hours, recipient="unused")
        write(home / "config.json", json.dumps(conf))
        settings(home, conf)
        return
    issue(app)
    machine = base64.b64encode(secrets.token_bytes(32))
    bootstrap = secrets.token_hex(32)
    recovery = recover if recover is not None else secrets.token_bytes(32)
    write(kit / "key", base64.b64encode(recovery))
    write(app / "machine", machine)
    write(app / "bootstrap.sha256", sha(bootstrap.encode()))
    write(app / "recovery.sha256", sha(recovery))
    identity, recipient = generate_identity()
    write(kit / "identity", identity)
    write(backup / "recipient", recipient)
    openssl("ecparam", "-name", "prime256v1", "-genkey", "-noout", "-out", backup / "sign.pem")
    public = openssl("pkey", "-in", backup / "sign.pem", "-pubout")
    for path in (app, backup, kit):
        write(path / "verify.pem", public)
    write(kit / "verify.sha256", sha(public))
    conf = dict(backups=str(backups), project="daybyday-" + secrets.token_hex(8),
                hours=hours, recipient=sha(recipient))
    write(home / "config.json", json.dumps(conf))
    settings(home, conf)
    return bootstrap


def setup(args):
    if (HOME / "config.json").exists():
        conf = load()
        check(args.backups is None or str(args.backups) == conf["backups"],
              "The backup folder is already set. No changes were made.")
        validate(Path(conf["backups"]))
        print("Existing installation preserved.")
        if args.kit:
            print("To relocate the kit, move the entire folder and pass the new path to --kit.")
        return
    check(args.kit and sys.stdin.isatty() and sys.stdout.isatty(),
          "Use an interactive terminal and specify --kit /path/to/kit.")
    validate(args.kit, exists=False, empty=True)
    docker_ready()
    build()
    create_installation(args.kit, args.backups or DEFAULT_BACKUPS, args.hours)
    check_mount()
    print("After configuring browser trust, run ./daybyday up and create your vault at https://localhost:7443/.")


def create_installation(kit, backups, hours):
    secret = prepare(HOME, backups, kit, hours)
    show_setup_code(secret, kit)
    print("Store this SHA-256 fingerprint of the backup verification key separately.")
    print(sha(read(kit / "verify.pem")))
    show_certificate()


def show_setup_code(secret, kit):
    print("Save this one-time setup code temporarily in your password manager.")
    print(secret)
    print("When creating the vault, use the contents of", kit / "key")
    print("Open the 'key' file in a private local viewer. Never enter 'identity' in the browser.")


def show_certificate():
    print("Verify the local CA fingerprint and follow the browser instructions in docs/operations/README.md.")
    print(HOME / "app/ca.crt")
    print(openssl("x509", "-in", HOME / "app/ca.crt", "-fingerprint", "-sha256", "-noout").decode())


def build():
    # No secret exists in the Docker build context. Compose requires valid
    # substitutions even for commands that cannot mount these placeholders.
    settings(HOME, {"project": "daybyday-build", "hours": 6,
                    "backups": str(DEFAULT_BACKUPS), "recipient": "none"})
    compose("build", "postgres", "app", "backup")


def port_free():
    try:
        with socket.socket() as sock:
            # A recently stopped HTTPS connection can still be in TIME_WAIT.
            sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            sock.bind(("127.0.0.1", 7443))
            sock.listen(1)
            return True
    except OSError:
        return False


def mcp_challenge(client):
    # Verify the route without credentials, cookies or redirects, even before vault setup.
    try:
        client.request("POST", "/api/mcp", body=b"{}", headers={"Content-Type": "application/json"})
        response = client.getresponse()
        return response.status == 401 and response.getheader("WWW-Authenticate") == 'Bearer realm="DayByDay"'
    finally:
        client.close()


def show_app_access():
    print("Open https://localhost:7443/ in your browser. Keep HTTPS and the localhost hostname.", flush=True)
    print("The app hosts the Watchdog and the routine scheduler.", flush=True)


def report_local_mcp(home, *, required=False):
    try:
        context = ssl.create_default_context(cafile=str(home / "app/ca.crt"))
        ready = mcp_challenge(http.client.HTTPSConnection("localhost", 7443, timeout=2, context=context))
    except (OSError, http.client.HTTPException, ValueError):
        ready = False
    if ready:
        print("Local MCP running at https://localhost:7443/api/mcp", flush=True)
    else:
        message = "Could not verify local MCP. Check the local certificate and retry ./daybyday status."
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
    raise SystemExit("The local app did not respond over HTTPS. Check status, the certificate and the local binding for port 7443.")


def tunnel_hostname(value):
    labels = value.lower().split(".")
    check(value.isascii() and len(value) <= 253 and len(labels) >= 2
          and all(re.fullmatch(r"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?", label) for label in labels)
          and re.fullmatch(r"[a-z]{2,63}", labels[-1])
          and labels[-1] not in ("localhost", "local", "internal", "test", "invalid", "example", "arpa"),
          "Enter a public hostname such as mcp.example.com without a scheme, port, wildcard or path.")
    return value.lower()


def validate_tunnel_token(token):
    # Catch pasted install commands, API keys and malformed connector credentials locally.
    try:
        fields = json.loads(base64.b64decode(token, validate=True)) if len(token) <= 4096 else None
        valid = (isinstance(fields, dict) and isinstance(fields["a"], str) and fields["a"]
                 and uuid.UUID(fields["t"]).int and base64.b64decode(fields["s"], validate=True))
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
        check(mcp_challenge(client), "Unexpected response. Check the hostname, Cloudflare routing and HTTPS policy.")
    except (OSError, http.client.HTTPException):
        raise SystemExit("The MCP route did not respond. Check DNS, TLS and ./daybyday tunnel status.") from None
    print("The HTTPS route returned the expected DayByDay Bearer challenge. No key was sent.")


def tunnel(args):
    marker, credential = HOME / "tunnel-hostname", HOME / "tunnel-token"
    if args.action == "check":
        return check_tunnel(configured_tunnel(HOME))
    if args.action == "status":
        hostname = configured_tunnel(HOME)
        print(f"Configured MCP endpoint https://{hostname}/api/mcp" if hostname else "MCP tunnel disabled.", flush=True)
        compose("ps", "--all", "tunnel", include_tunnel=True)
        return
    if args.action == "disable":
        compose("rm", "--stop", "--force", "tunnel", include_tunnel=True)
        marker.unlink(missing_ok=True)
        credential.unlink(missing_ok=True)
        print("MCP tunnel disabled and local token removed. Run ./daybyday down and ./daybyday up "
              "to close the private listener if the app is running.")
        return

    hostname = tunnel_hostname(args.hostname)
    check(sys.stdin.isatty() and sys.stdout.isatty(), "Use an interactive terminal to configure the tunnel.")
    check(not compose("ps", "--all", "--services", "app", "backup", "tunnel",
                      include_tunnel=True, capture=True).strip(),
          "Run ./daybyday down before configuring or replacing the MCP tunnel.")
    print(f"Use a dedicated Cloudflare tunnel for {hostname} with service URL http://app:8081.")
    try:
        with warnings.catch_warnings():
            warnings.simplefilter("error", getpass.GetPassWarning)
            token = getpass.getpass("Cloudflare tunnel token (hidden): ")
    except (EOFError, getpass.GetPassWarning):
        raise SystemExit("A private terminal prompt is required. No tunnel settings were changed.") from None
    validate_tunnel_token(token)
    with tempfile.TemporaryDirectory(dir=HOME) as stage:
        stage = Path(stage)
        write(stage / credential.name, token)
        write(stage / marker.name, hostname)
        # Publish the enablement marker last. An interruption leaves the tunnel off.
        marker.unlink(missing_ok=True)
        (stage / credential.name).replace(credential)
        (stage / marker.name).replace(marker)
    print("MCP tunnel configured. Run ./daybyday up to start it.")


def doctor():
    print(platform.system(), platform.machine(), platform.python_version(), flush=True)
    call("openssl", "version")
    print("Loopback port 7443", "available" if port_free() else "in use or restricted", flush=True)
    configured = (HOME / "config.json").exists()
    if configured:
        conf = load()
        validate(Path(conf["backups"]))
        enough(Path(conf["backups"]))
        openssl("verify", "-CAfile", HOME / "app/ca.crt", "-verify_hostname", "localhost",
                HOME / "app/tls.crt")
        print(openssl("x509", "-in", HOME / "app/tls.crt", "-enddate", "-noout").decode())
        for sub in ("app", "postgres", "migrator", "backup"):
            validate(HOME / sub)
            for item in (HOME / sub).iterdir():
                read(item)
        check(sha(read(HOME / "backup/recipient")) == conf["recipient"],
              "Backup recipient mismatch.")
    else:
        print("Setup has not run yet.", flush=True)
    docker_ready()
    if configured:
        compose("--profile", "tools", "config", "-q")
        check_mount()
        print("Verified the private mount and read-only access for the app.")


def request_backup():
    try:
        running = set(compose("ps", "--status", "running", "--services", "postgres", "backup", "app",
                              capture=True, stderr=sp.DEVNULL).split())
    except sp.CalledProcessError:
        raise SystemExit("Could not check backup services. Check Docker and run ./daybyday status.") from None

    missing = [name for service, name in ((b"postgres", "PostgreSQL"), (b"backup", "the backup worker"))
               if service not in running]
    if missing:
        start = "./daybyday down then ./daybyday up" if running & {b"app", b"backup"} else "./daybyday up"
        raise SystemExit(f"Backup requires {' and '.join(missing)} to be running. Run {start}. "
                         "On first use, create your vault at https://localhost:7443 before retrying.")

    try:
        result = compose("run", "--rm", "--no-deps", "-T", "backup", "request",
                         capture=True, stderr=sp.DEVNULL).strip()
        check(result, "Open https://localhost:7443 and create your vault before requesting a backup.")
        print(str(uuid.UUID(result.decode("ascii"))))
    except (sp.CalledProcessError, ValueError):
        raise SystemExit("Could not confirm the backup request. Check PostgreSQL and recent requests "
                         "with ./daybyday status before retrying.") from None


def migrate():
    check(not compose("ps", "--services", "app", "backup", capture=True).strip(),
          "Stop the app and backup worker with ./daybyday down before running migrations.")
    compose("up", "-d", "--wait", "--no-build", "postgres")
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


def recovery(args):
    previous = None
    source = args.source
    if source is None:
        previous = load()
        source = Path(previous["backups"])
    validate(source)
    validate(args.kit)
    separate(source, args.kit)
    identifier = str(args.id)
    for ext in ("age", "json"):
        file = source / f"{identifier}.{ext}"
        check(file.is_file() and not file.is_symlink(), "Invalid or incomplete backup pair.")
    check(sha(read(args.kit / "verify.pem")) == read(args.kit / "verify.sha256").decode(),
          "Recovery kit fingerprint mismatch.")
    recovery_key = read(args.kit / "key").strip()
    raw = base64.b64decode(recovery_key, validate=True)
    check(len(raw) == 32, "Invalid recovery kit.")
    password = None
    if args.promote:
        check(args.new_home and args.new_kit and args.backups and sys.stdin.isatty(),
              "Promotion requires --new-home, --new-kit, --backups and an interactive terminal.")
        separate(source, args.kit, args.new_home, args.new_kit, args.backups)
        validate(args.new_kit, exists=False, empty=True)
        if (HOME / "config.json").exists():
            installed = load()
            separate(HOME, Path(installed["backups"]), args.new_home, args.new_kit, args.backups)
        check(input("Enter the backup ID to confirm promotion to a new installation: ") == identifier,
              "Cancelled.")
        password = getpass.getpass("New owner passphrase: ")
        check(16 <= len(password.strip()) <= 256 and len(set(password)) >= 6,
              "Use 16 to 256 characters with at least six distinct characters.")
        check(password == getpass.getpass("Repeat the passphrase: "), "The passphrases do not match.")
    docker_ready()
    try:
        call("docker", "image", "inspect", "--format", "{{.Id}}",
             IMAGE, "daybyday-host:local", "daybyday-postgres:local",
             stderr=sp.DEVNULL, capture=True)
    except sp.CalledProcessError:
        build()
    with compose_tempdir("day-recovery-") as tmp:
        base = Path(tmp).resolve()
        home = args.new_home if args.promote else base / "installation"
        backups = args.backups if args.promote else base / "backups"
        kit = args.new_kit if args.promote else base / "kit"
        prepare(home, backups, kit, 6, recover=raw, dry=args.dry_run)
        write(home / "restoring", identifier)
        # Mount only the age identity and trusted verification key. The data
        # recovery key goes to the isolated verifier exclusively on stdin.
        read(args.kit / "identity")
        os.environ.update(DAY_SOURCE=str(source), DAY_IDENTITY=str(args.kit / "identity"),
                          DAY_PUBLIC=str(args.kit / "verify.pem"))
        try:
            migrate()
            run = ("run", "--rm", "--no-deps", "-T")
            compose(*run, "recovery", "restore", identifier)
            compose(*run, "migrate", "--verify-kit", data=recovery_key + b"\n")
            if args.promote:
                maintain(home, "--recover-kit", recovery_key + b"\n" + password.encode() + b"\n")
                (home / "restoring").unlink()
                print("New installation ready with services stopped. Set DAY_HOME and install the new CA.")
            print("Restore and vault unlock verified.")
        finally:
            if args.promote:
                compose("down")
            else:
                # Unique project generated above. Never target the live volume.
                compose("down", "--volumes")
    if previous:
        write(HOME / ("verified-" + secrets.token_hex(8)),
              json.dumps({"id": identifier, "utc": datetime.now(timezone.utc).isoformat()}))


def rotate(kit):
    check(sys.stdin.isatty(), "Use an interactive terminal.")
    validate(kit)
    docker_ready()

    def running(service):
        return compose("ps", "--status", "running", "--services", service, capture=True).strip()

    def require_stopped():
        check(not running("app"), "Stop the installation with ./daybyday down before rotating the key.")

    require_stopped()
    database_was_running = bool(running("postgres"))
    try:
        compose("up", "-d", "--wait", "--no-build", "postgres")
        result = compose("run", "--rm", "--no-deps", "-T", "backup", "fresh", capture=True)
        identifier = uuid.UUID(result.decode().strip())
        print("Pre-rotation backup", identifier)
        recovery(argparse.Namespace(id=identifier, source=None, kit=kit, promote=False, dry_run=True))
        load()
        require_stopped()
        phrase = getpass.getpass("Enter the current owner passphrase to authorize rotation: ")
        recovery_key = read(kit / "key").strip()
        maintain(HOME, "--rotate-key",
                 str(identifier).encode() + b"\n" + phrase.encode() + b"\n" + recovery_key + b"\n")
        print("Data key rotated. Create another backup after restarting.")
    finally:
        load()
        if not database_was_running and not running("app"):
            compose("stop", "postgres")


def up(conf):
    hostname = configured_tunnel(HOME)
    validate(Path(conf["backups"]))
    check_mount()
    migrate()
    os.environ["DAY_MCP_HOSTNAME"] = hostname
    compose("up", "-d", "--no-build", "app", "backup", include_tunnel=bool(hostname))
    initialized = wait_for_tls(HOME)
    if hostname:
        try:
            compose("up", "-d", "--no-build", "--no-deps", "--wait", "--wait-timeout", "75",
                    "tunnel", include_tunnel=True)
        except sp.CalledProcessError:
            raise SystemExit("The local app is running. Check the connector with ./daybyday tunnel status "
                             "and the route in Cloudflare.") from None
        print(f"Cloudflare connector ready. Verify https://{hostname}/api/mcp with your MCP client.")
    return initialized


def confirm(question):
    return input(question + " [y/N] ").strip().lower() in ("y", "yes")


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
        elif (platform.system() == "Linux" and endpoint in ("unix:///var/run/docker.sock", "unix:///run/docker.sock")
              and not Path(endpoint[7:]).exists() and shutil.which("systemctl")
              and confirm("Start Docker Engine with sudo systemctl start docker?")):
            call("sudo", "systemctl", "start", "docker")
        else:
            raise SystemExit("Start your local Docker service and verify that docker info works without sudo. "
                             "See docs/operations/README.md for Docker access.") from None
    try:
        docker_ready()
    except sp.CalledProcessError:
        raise SystemExit("Docker is unavailable. Check docker info as your own account and rerun ./setup.sh.") from None


def ask_folder(label, default, *others):
    while True:
        entry = input(f"{label} [{default}] ").strip()
        try:
            folder = Path(entry).expanduser() if entry else default
            validate(folder, exists=False, empty=True)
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
    print("Choose separate, new or empty private folders. Press Return to accept each default.")
    base = default_data_folder()
    kit = ask_folder("Recovery kit folder", base / "kit", HOME)
    backups = ask_folder("Encrypted backup folder", base / "backups", HOME, kit)
    while True:
        value = input("Hours between automatic backups, 1 to 168 [6] ").strip() or "6"
        if value.isdecimal() and len(value) <= 3 and 1 <= int(value) <= 168:
            return kit, backups, int(value)
        print("Enter a whole number from 1 to 168.")


def running_services():
    return set(compose("ps", "--status", "running", "--services", include_tunnel=True,
                       capture=True).decode().split())


def database_volume_exists(project):
    names = call("docker", "volume", "ls", "--filter", f"label=com.docker.compose.project={project}",
                 "--format", "{{.Name}}", capture=True)
    return f"{project}_pgdata" in names.decode().splitlines()


def check_recovery_key(kit):
    validate(HOME / "app")
    check((kit / "key").is_file(), "Recovery key missing. Restore the original kit folder, including key, "
          "or select the folder where you moved it. See docs/operations/README.md.")
    validate(kit)
    separate(HOME, kit)
    check((kit / "key").stat().st_size <= 256, "Invalid recovery key. Check the original kit folder.")
    try:
        raw = base64.b64decode(read(kit / "key").strip(), validate=True)
    except ValueError:
        raise SystemExit("Invalid recovery key. Check the original kit folder.") from None
    check(len(raw) == 32 and secrets.compare_digest(sha(raw).encode(), read(HOME / "app/recovery.sha256")),
          "The recovery key does not match this installation. Check the original kit folder.")
    print("Verified the vault recovery key in", kit / "key")


def require_uninitialized():
    try:
        context = ssl.create_default_context(cafile=str(HOME / "app/ca.crt"))
        initialized = session_initialized(context)
    except (OSError, http.client.HTTPException, ValueError, AttributeError):
        raise SystemExit("Could not verify the vault over local HTTPS. Check ./daybyday status "
                         "and the certificate.") from None
    check(initialized is False, "A vault already exists. Unlock it with your passphrase. No setup code was changed.")


def offer_setup_code(kit=None):
    check(sys.stdin.isatty() and sys.stdout.isatty(), "Use a private interactive terminal for setup codes.")
    print("No vault exists yet. A replacement setup code invalidates the previous code.")
    if not confirm("Generate a replacement setup code?"):
        print("Keeping the original setup code.")
        return
    if kit is None:
        default = default_data_folder() / "kit"
        entry = input(f"Recovery kit folder [{default}] ").strip()
        try:
            kit = Path(entry).expanduser() if entry else default
        except RuntimeError:
            raise SystemExit("Use an absolute kit folder path or a path starting with ~/.") from None
    check_recovery_key(kit)
    # Serialize local replacements. The app reads this digest on each registration attempt.
    with (HOME / "config.json").open("rb") as guard, tempfile.TemporaryDirectory(dir=HOME) as tmp:
        fcntl.flock(guard, fcntl.LOCK_EX)
        secret = secrets.token_hex(32)
        staged = Path(tmp) / "bootstrap.sha256"
        write(staged, sha(secret.encode()))
        require_uninitialized()
        staged.replace(HOME / "app/bootstrap.sha256")
    show_setup_code(secret, kit)


def show_launch_result(initialized, *, existing):
    missing = {"postgres", "app", "backup"} - running_services()
    check(not missing, "Some services stopped during startup. Run ./daybyday status and ./daybyday doctor.")
    if initialized is False:
        if existing:
            offer_setup_code()
        print("Create your vault with your saved setup code, a new passphrase and the contents of the kit's key file.")
        print("Save the MCP key when the app shows it. It reads only today's counts and has no automatic expiry.")
    print("Use ./daybyday status to check services and ./daybyday down to stop them.")


def guided_start():
    check(sys.stdin.isatty() and sys.stdout.isatty(), "Use a private interactive terminal for setup.")
    existing = (HOME / "config.json").exists()
    conf = load() if existing else None
    prepare_docker()
    running = running_services() if existing else set()
    if "app" not in running:
        check(port_free(), "Port 7443 is in use. Free it before running ./setup.sh.")
    print("Configuration folder", HOME)
    if existing:
        validate(Path(conf["backups"]))
        hostname = configured_tunnel(HOME)
        volume_exists = database_volume_exists(conf["project"])
        if not volume_exists:
            print("The database volume is missing in this Docker context. If you already created a vault, "
                  "check the Docker context or follow docs/operations/recovery.md.")
            check(not running and input("Only for an unfinished first installation, type INITIALIZE to create "
                                        "an empty database. ") == "INITIALIZE", "No database was created.")
        print("Keeping the current configuration, recovery keys and backup folder.")
        if hostname:
            print(f"Starting this release will reconnect the configured MCP tunnel at {hostname}.")
        print("A release can apply migrations. Verify a recent backup before upgrading an existing vault.")
        if "app" in running:
            print("If you lost your setup code, answer no to the restart to check the running app.")
        if running and not confirm("Publish this release and restart the running services?"):
            check("app" in running, "Services left unchanged. Run ./daybyday status to inspect them.")
            print("Keeping the running version.")
            return show_launch_result(wait_for_tls(HOME), existing=True)
        if not running:
            check(confirm("Publish and start this release?"), "Setup cancelled. No services started.")
    else:
        options = installation_options()

    print("Downloading dependencies, publishing .NET in Release and preparing the production web app...", flush=True)
    try:
        build()
    except sp.CalledProcessError:
        raise SystemExit("Release preparation failed. Check Docker, network access and disk space, "
                         "then rerun ./setup.sh. No services were stopped.") from None
    if existing:
        # build() uses a separate Compose project. Restore the selected installation before any service change.
        check(load() == conf and configured_tunnel(HOME) == hostname and running_services() == running
              and database_volume_exists(conf["project"]) == volume_exists,
              "The installation changed during publication. Check ./daybyday status and rerun ./setup.sh.")
        show_certificate()
        if running:
            compose("down", include_tunnel=True)
    else:
        create_installation(*options)
        input("Save the one-time setup code and fingerprints now. Press Return to start DayByDay. ")
        conf = load()
    print("Checking mounts, applying EF Core migrations and starting the production services...", flush=True)
    show_launch_result(up(conf), existing=existing)


def main():
    os.umask(0o077)
    check(os.getuid() != 0, "Run as a local, non-root user.")
    parser = argparse.ArgumentParser(prog="./daybyday")
    commands = parser.add_subparsers(dest="command", required=True)
    for command in ("doctor", "up", "down", "status", "lock", "backup", "renew", "build", "migrate"):
        commands.add_parser(command)
    commands.add_parser("start", help="Guided production setup and launch. Use ./setup.sh to check host tools first.")
    actions = commands.add_parser("tunnel", help="Manage the optional Cloudflare MCP tunnel.").add_subparsers(
        dest="action", required=True)
    actions.add_parser("configure").add_argument("--hostname", required=True, help="Public hostname, e.g. mcp.example.com")
    actions.add_parser("status")
    actions.add_parser("check", help="Check the public HTTPS route without sending a key.")
    actions.add_parser("disable")
    retention = commands.add_parser("retention")
    for label, default in (("days", 7), ("weeks", 4), ("months", 6)):
        retention.add_argument("--" + label, type=int, default=default)
    commands.add_parser("verify").add_argument("id", type=uuid.UUID)
    existing_kit = "Absolute path to the private recovery kit folder."
    commands.add_parser("check-key", help="Verify the vault recovery key without displaying it.").add_argument(
        "--kit", type=Path, required=True, help=existing_kit)
    commands.add_parser("setup-code", help="Replace a lost setup code before creating your vault.").add_argument(
        "--kit", type=Path, required=True, help=existing_kit)
    new_kit = ("Absolute path to a new or empty private folder for the recovery kit. "
               "It can be on the same disk as the installation.")
    commands.add_parser("rotate-key").add_argument("--kit", type=Path, required=True, help=existing_kit)
    start = commands.add_parser("setup")
    start.add_argument("--kit", type=Path, help=new_kit)
    start.add_argument("--backups", type=Path)
    start.add_argument("--hours", type=int, default=6)
    restore = commands.add_parser("restore")
    mode = restore.add_mutually_exclusive_group(required=True)
    mode.add_argument("--dry-run", action="store_true")
    mode.add_argument("--promote", action="store_true")
    restore.add_argument("id", type=uuid.UUID)
    restore.add_argument("--kit", type=Path, required=True, help=existing_kit)
    restore.add_argument("--from", dest="source", type=Path)
    restore.add_argument("--new-home", type=Path)
    restore.add_argument("--new-kit", type=Path, help=new_kit)
    restore.add_argument("--backups", type=Path)
    args = parser.parse_args()
    cmd = args.command
    if cmd == "start":
        return guided_start()
    if cmd == "build":
        docker_ready()
        return build()
    if cmd == "doctor":
        return doctor()
    if cmd == "setup":
        return setup(args)
    if cmd == "restore":
        return recovery(args)
    conf = load(incomplete=cmd in ("status", "down") or (cmd == "tunnel" and args.action != "configure"))
    if cmd == "check-key":
        return check_recovery_key(args.kit)
    if cmd == "setup-code":
        require_uninitialized()
        return offer_setup_code(args.kit)
    local_docker()
    if cmd == "tunnel":
        return tunnel(args)
    if cmd == "migrate":
        return migrate()
    if cmd == "up":
        return up(conf)
    elif cmd == "down":
        compose("down", include_tunnel=True)
    elif cmd == "status":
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
            compose("run", "--rm", "--no-deps", "-T", "backup", "status")
    elif cmd == "lock":
        compose("run", "--rm", "--no-deps", "-T", "recovery", "lock")
    elif cmd == "rotate-key":
        rotate(args.kit)
    elif cmd == "renew":
        check(sys.stdin.isatty() and input("Replace the local CA and certificate? Type RENEW to confirm: ")
              == "RENEW", "Cancelled.")
        issue(HOME / "app")
        print("Remove the old trust entry, follow the browser instructions in docs/operations/README.md "
              "and restart the app.")
    elif cmd == "retention":
        ids = [json.loads(read(path))["id"] for path in HOME.glob("verified-*")]
        limits = (args.days, args.weeks, args.months)
        check(all(1 <= limit <= 3650 for limit in limits), "Use retention limits between 1 and 3650.")
        compose("run", "--rm", "--no-deps", "-T", "backup", "retention", *map(str, limits), *ids)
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
