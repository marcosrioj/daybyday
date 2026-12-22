"""Operate one local DayByDay installation on the local Docker daemon."""

import argparse
import base64
import fcntl
import getpass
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
import tarfile
import tempfile
import time
import uuid
import warnings
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
HOME = Path(os.getenv("DAY_HOME", Path.home() / ".local/share/daybyday"))
DEFAULT_WEB_HOSTNAME = "daybyday.marcoslima.ca"


def check(condition, message):
    if not condition:
        raise SystemExit(message)


def call(*args, data=None, capture=False, private=None, **options):
    # The private values reach only the one process that needs them, as environment variables.
    return sp.run(
        args,
        input=data,
        check=True,
        stdout=sp.PIPE if capture else options.pop("stdout", None),
        env={
            **os.environ,
            **(private or {}),
            "COMPOSE_DISABLE_ENV_FILE": "1",
            "COMPOSE_PARALLEL_LIMIT": "2",
        },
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


def write(path, data):
    with path.open("xb") as file:
        os.fchmod(file.fileno(), 0o600)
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


def show_certificate():
    print(
        "Verify the local CA fingerprint and follow the browser instructions in docs/operations/README.md."
    )
    print(HOME / "app/ca.crt")
    print(openssl("x509", "-in", HOME / "app/ca.crt", "-fingerprint", "-sha256", "-noout").decode())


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


def configured_web(home) -> str | None:
    """Only guided setup may choose a default for an installation with no saved preference."""
    path = home / "tunnel-web-hostname"
    if not path.exists() and not path.is_symlink():
        return None
    value = read(path).decode("ascii")
    return "" if value == "disabled" else tunnel_hostname(value)


def mcp_challenge(hostname):
    client = http.client.HTTPSConnection(hostname, timeout=10, context=ssl.create_default_context())
    try:
        client.request("POST", "/", body=b"{}", headers={"Content-Type": "application/json"})
        response = client.getresponse()
        return response.status, response.getheader("WWW-Authenticate")
    finally:
        client.close()


def public_dns_challenge(hostname):
    # Ignore curl configuration so it cannot add credentials or follow redirects.
    try:
        result = call(
            "curl",
            "--disable",
            "--silent",
            "--max-time",
            "15",
            "--noproxy",
            "*",
            "--doh-url",
            "https://cloudflare-dns.com/dns-query",
            "--output",
            os.devnull,
            "--write-out",
            "%{response_code}\n%header{www-authenticate}",
            "--header",
            "Content-Type: application/json",
            "--data",
            "{}",
            f"https://{hostname}/",
            capture=True,
            stderr=sp.DEVNULL,
        )
    except (OSError, sp.CalledProcessError):
        raise SystemExit(
            "Public DNS check failed. Check curl 7.84+ with DNS over HTTPS, TLS and network access."
        ) from None
    code, _, challenge = result.partition(b"\n")
    check(len(code) == 3 and code.isdigit(), "Unexpected status from curl.")
    return int(code), challenge.decode("ascii", errors="replace")


def check_tunnel(hostname, *, public_dns=False):
    check(hostname, "Configure the Docker tunnel before checking its route.")
    try:
        probe = public_dns_challenge if public_dns else mcp_challenge
        status, challenge = probe(hostname)
    except socket.gaierror:
        raise SystemExit(
            "Local DNS could not resolve the MCP hostname. To test with Cloudflare DNS, run "
            "./daybyday tunnel check --public-dns. Local clients can use https://localhost:7443/api/mcp."
        ) from None
    except (OSError, http.client.HTTPException):
        raise SystemExit(
            "The MCP route did not respond. Check DNS, TLS and ./daybyday tunnel status."
        ) from None
    check(
        status != 404,
        "POST / returned 404. Check the published hostname and leave Path empty in Cloudflare. "
        "See docs/integrations/cloudflare-tunnel.md.",
    )
    check(
        status == 401 and challenge == 'Bearer realm="DayByDay"',
        f"Unexpected response to POST / (HTTP {status}). Check the hostname, tunnel and HTTPS policy.",
    )
    print("POST / returned HTTP 401 with the DayByDay Bearer challenge. No key was sent.")


def read_hidden(prompt):
    try:
        with warnings.catch_warnings():
            warnings.simplefilter("error", getpass.GetPassWarning)
            return getpass.getpass(f"{prompt} (hidden, Ctrl+C to cancel) > ")
    except (EOFError, getpass.GetPassWarning):
        raise SystemExit("Cancelled. Use a private terminal that can hide your input.") from None


def read_tunnel_token():
    print("DayByDay runs cloudflared only in Docker Compose. Use one connector for this tunnel.")
    print("Cloudflare can see application traffic. Keep MCP keys out of this prompt.")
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
        marker.unlink(missing_ok=True)
        (stage / credential.name).replace(credential)
        (stage / marker.name).replace(marker)


def tunnel_port(home):
    path = home / "tunnel-port"
    port = read(path).decode("ascii") if path.exists() else "8081"
    check(port in ("8081", "8082"), "Use a supported private MCP port.")
    return port


def show_tunnel_routes(hostname):
    print(f"Docker tunnel hostname: {hostname}")
    print(f"External MCP uses https://{hostname} via http://app:{tunnel_port(HOME)}")
    print(
        "In the Cloudflare route, leave Path empty. Each user has their own MCP address, "
        f"https://{hostname}/<user ID>, shown in Settings → MCP access."
    )
    print("The owner's older addresses, POST / and POST /api/mcp, still work.")
    print("Manage the MCP Bearer key and permissions in local Settings.")
    print("Gmail notifications use POST /api/mail/push with a Google-signed token.")
    web = configured_web(HOME)
    if web:
        print(f"Saved browser route: https://{web}/ via http://app:{tunnel_port(HOME)}")
    else:
        print("Saved browser route: disabled. Local sign-in remains available.")


def tunnel(args):
    marker, credential = HOME / "tunnel-hostname", HOME / "tunnel-token"
    web = HOME / "tunnel-web-hostname"
    if args.action == "web":
        if args.disable:
            replace_private(web, "disabled")
            print("Browser access will stay local across updates. MCP and Gmail are unchanged.")
        else:
            hostname = configured_tunnel(HOME)
            check(hostname, "Configure the Docker tunnel first.")
            replace_private(web, tunnel_hostname(args.hostname))
            show_tunnel_routes(hostname)
        print(
            "This takes effect only after an app restart. See docs/integrations/cloudflare-tunnel.md."
        )
        return
    if args.action == "origin":
        hostname = configured_tunnel(HOME)
        check(hostname, "Configure the Docker tunnel first.")
        replace_private(HOME / "tunnel-port", args.port)
        show_tunnel_routes(hostname)
        print("Run ./setup.sh to apply the private port.")
        return
    if args.action == "check":
        return check_tunnel(configured_tunnel(HOME), public_dns=args.public_dns)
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
        marker.unlink(missing_ok=True)
        credential.unlink(missing_ok=True)
        web.unlink(missing_ok=True)
        (HOME / "tunnel-port").unlink(missing_ok=True)
        print(
            "Docker tunnel disabled and local token removed. Run ./daybyday down and ./daybyday up "
            "to close the private listener if the app is running."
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


def add_tunnel_commands(command):
    actions = command("tunnel", "Manage the optional Cloudflare tunnel.").add_subparsers(
        dest="action", required=True
    )
    command(
        "configure", "Save a named tunnel. Enter its token at the hidden prompt.", group=actions
    ).add_argument("--hostname", required=True, help="Public DNS name only, e.g. mcp.example.com")
    command(
        "origin", "Match an existing Docker tunnel to its private MCP port.", group=actions
    ).add_argument("--port", choices=["8081", "8082"], required=True)
    web = command(
        "web",
        "Set the browser hostname for the next app start. Keep the MCP and Gmail routes.",
        group=actions,
    ).add_mutually_exclusive_group(required=True)
    web.add_argument("--hostname", help="Public DNS name for browser sign-in.")
    web.add_argument("--disable", action="store_true", help="Disable remote browser access alone.")
    command("status", "Show saved routes and Docker connector state.", group=actions)
    probe = command("check", "Test POST / on the public MCP hostname without a key.", group=actions)
    probe.add_argument(
        "--public-dns",
        action="store_true",
        help="Use Cloudflare DNS over HTTPS and a direct curl connection for this check only.",
    )
    command(
        "disable",
        "Stop the local connector and remove its saved token and hostname.",
        group=actions,
    )


def settings(home, project):
    check(re.fullmatch("daybyday-[a-f0-9]{16}", project), "Invalid local project.")
    os.environ.update(
        DAY_HOME=str(home),
        DAY_PROJECT=project,
        DAY_UID=str(os.getuid()),
        DAY_GID=str(os.getgid()),
        DAY_MCP_HOSTNAME="",
        DAY_WEB_HOSTNAME="",
        DAY_MCP_PORT="8081",
    )
    os.environ.pop("COMPOSE_PROFILES", None)


def load():
    validate(HOME)
    conf = json.loads(read(HOME / "config.json"))
    settings(HOME, conf["project"])
    return conf


def compose(*args, include_tunnel=False, **options):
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
        *overlay,
        *args,
        private=runtime_environment(Path(os.environ["DAY_HOME"])),
        **options,
    )


def replace_private(path, data):
    with tempfile.TemporaryDirectory(dir=path.parent) as stage:
        candidate = Path(stage) / path.name
        write(candidate, data)
        candidate.replace(path)


def owner_address(address):
    normalized = address.strip().lower()
    check(re.fullmatch(r"[a-z0-9.]{1,64}@gmail[.]com", normalized), "Enter one Gmail address.")
    return normalized


# What the application and its database receive as environment variables. Each value is read from a private file on
# this computer when a command starts Compose. A container never gets a file, a folder or a socket for them.
RUNTIME_FILES = {
    "DAY_OWNER_EMAIL": "owner-email",
    "DAY_TLS_CERT": "tls.crt",
    "DAY_TLS_KEY": "tls.key",
    "DAY_STORAGE_ACCESS_KEY": "storage-access-key",
    "DAY_STORAGE_SECRET_KEY": "storage-secret-key",
    "DAY_DB_APP_PASSWORD": "database-app-password",
    "DAY_DB_MIGRATOR_PASSWORD": "database-migrator-password",
    "DAY_VAULT_KEY": "vault-key",
}
# The values the owner chooses, one NAME=value line each in DAY_HOME/day.env. Nothing else is accepted there.
OPERATOR_KEYS = (
    "DAY_OPENAI_API_KEY",
    "DAY_OPENAI_MODEL",
    "DAY_OPENAI_REASONING",
    "DAY_GOOGLE_CLIENT_ID",
    "DAY_GOOGLE_CLIENT_SECRET",
    "DAY_GOOGLE_SCHEDULE_CLIENT_ID",
    "DAY_GOOGLE_SCHEDULE_CLIENT_SECRET",
)


def read_operator_settings(home):
    path = home / "day.env"
    if not path.exists() and not path.is_symlink():
        return {}
    values = {}
    for number, line in enumerate(read(path).decode().splitlines(), 1):
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        name, equals, value = line.partition("=")
        name, value = name.strip(), value.strip()
        check(
            equals and name in OPERATOR_KEYS and name not in values,
            f"Line {number} of day.env is not a supported NAME=value setting.",
        )
        if len(value) >= 2 and value[0] == value[-1] and value[0] in "\"'":
            value = value[1:-1]
        check(
            all(32 <= ord(c) < 127 for c in value) and len(value) <= 1024,
            f"Line {number} of day.env has an unsupported value.",
        )
        values[name] = value
    return values


def write_operator_settings(home, values):
    replace_private(
        home / "day.env",
        "# Settings for the DayByDay application. Values are passed as environment variables.\n"
        + "".join(f"{name}={values[name]}\n" for name in OPERATOR_KEYS if values.get(name)),
    )


def runtime_environment(home):
    values = {}
    for name, file in RUNTIME_FILES.items():
        path = home / "app" / file
        if path.exists() or path.is_symlink():
            values[name] = read(path).decode().strip()
    return {**values, **read_operator_settings(home)}


def prepare_storage(home):
    # Attachments and backups live in the object store. Its data folder is private to this installation, and its two keys
    # are generated once and never replaced.
    folder = home / "storage"
    if not folder.exists():
        make_dir(folder)
    validate(folder)
    check(os.access(folder, os.W_OK | os.X_OK), "Cannot write to the storage folder.")
    for name, size in (("storage-access-key", 10), ("storage-secret-key", 20)):
        key = home / "app" / name
        if not key.exists():
            write(key, secrets.token_hex(size))


def prepare_secrets(home):
    # The database passwords and the key that encrypts every stored Google grant. They are generated once, an
    # installation from an earlier release gets them here, and they are never replaced.
    for name, value in (
        ("database-app-password", lambda: secrets.token_hex(24)),
        ("database-migrator-password", lambda: secrets.token_hex(24)),
        ("vault-key", lambda: base64.b64encode(secrets.token_bytes(32)).decode()),
    ):
        path = home / "app" / name
        if not path.exists():
            write(path, value())


def create_installation(home, owner, previous=None):
    make_dir(home)
    make_dir(home / "app")
    write(home / "app/owner-email", owner_address(owner))
    if previous:
        for name in (
            "app/ca.crt",
            "app/tls.crt",
            "app/tls.key",
            "day.env",
            "tunnel-hostname",
            "tunnel-token",
            "tunnel-port",
        ):
            if (previous / name).exists():
                write(home / name, read(previous / name))
        configured_tunnel(home)
    if not (home / "app/tls.key").exists():
        issue(home / "app")
    prepare_storage(home)
    prepare_secrets(home)
    write(
        home / "config.json", json.dumps(dict(format=2, project="daybyday-" + secrets.token_hex(8)))
    )


def configure_google(path):
    check(
        path.is_file()
        and not path.is_symlink()
        and path.stat().st_size <= 65536
        and not contains(REPO, path.resolve()),
        "Choose the downloaded Google Web application JSON outside the checkout.",
    )
    document = json.loads(path.read_bytes())
    client = document.get("web") if isinstance(document, dict) else None
    check(isinstance(client, dict), "Choose a Web application client.")
    identifier, secret = client.get("client_id"), client.get("client_secret")
    check(
        isinstance(identifier, str)
        and re.fullmatch(r"[a-zA-Z0-9.-]+[.]apps[.]googleusercontent[.]com", identifier)
        and 28 < len(identifier) <= 256
        and isinstance(secret, str)
        and re.fullmatch(r"[!-~]{1,512}", secret),
        "Invalid Google Web application credentials.",
    )
    for authority in ("localhost:7443", configured_web(HOME)):
        if authority:
            callback = f"https://{authority}/api/session/google/callback"
            check(
                isinstance(client.get("redirect_uris"), list)
                and callback in client["redirect_uris"],
                f"Register {callback} and download the client again.",
            )
    values = read_operator_settings(HOME)
    values.update(DAY_GOOGLE_CLIENT_ID=identifier, DAY_GOOGLE_CLIENT_SECRET=secret)
    write_operator_settings(HOME, values)
    print(
        "Google Web client saved in DAY_HOME/day.env. Run ./daybyday up, then sign in locally and "
        "check Settings → Google."
    )


def configure_openai(model, reasoning):
    check(
        re.fullmatch(r"[A-Za-z0-9._:-]{1,128}", model)
        and reasoning in (None, "none", "minimal", "low", "medium", "high", "xhigh", "max"),
        "Use a model name and one reasoning level: none, minimal, low, medium, high, xhigh or max.",
    )
    check(
        sys.stdin.isatty() and sys.stdout.isatty(),
        "Use an interactive terminal to enter the OpenAI key.",
    )
    key = read_hidden("Paste the OpenAI Platform API key for all of DayByDay")
    check(
        re.fullmatch(r"[A-Za-z0-9_-]{20,512}", key),
        "That is not an OpenAI Platform API key. Paste only the key.",
    )
    values = read_operator_settings(HOME)
    values.update(DAY_OPENAI_API_KEY=key, DAY_OPENAI_MODEL=model)
    values.pop("DAY_OPENAI_REASONING", None)
    if reasoning:
        values["DAY_OPENAI_REASONING"] = reasoning
    write_operator_settings(HOME, values)
    print("OpenAI settings saved in DAY_HOME/day.env. Run ./daybyday up to apply them.")


def wait_for_tls(home):
    context = ssl.create_default_context(cafile=str(home / "app/ca.crt"))
    for _ in range(45):
        client = http.client.HTTPSConnection("localhost", 7443, timeout=3, context=context)
        try:
            client.request("GET", "/api/session")
            response = client.getresponse()
            if response.status == 200:
                session = json.loads(response.read(4096))
                if (
                    session.get("authenticated") is False
                    and type(session.get("configured")) is bool
                    and isinstance(session.get("csrf"), str)
                    and re.fullmatch("[a-fA-F0-9]{64}", session["csrf"])
                ):
                    print("Local HTTPS ready at https://localhost:7443/")
                    if not session["configured"]:
                        print(
                            "Google is not configured. Run ./daybyday google configure --client FILE, "
                            "then ./daybyday up."
                        )
                    return
        except ssl.SSLCertVerificationError:
            raise SystemExit("Verify the local certificate and port 7443.") from None
        except (OSError, http.client.HTTPException):
            pass
        finally:
            client.close()
        time.sleep(1)
    raise SystemExit("HTTPS did not become ready. Check ./daybyday status.")


def build():
    settings(HOME, "daybyday-0000000000000000")
    compose("build", "postgres", "storage", "app")


def migrate():
    check(not running_services() & {"app", "tunnel"}, "Stop the application before migrating.")
    compose("up", "-d", "--no-build", "--wait", "postgres")
    for service in ("migrate", "permissions"):
        compose("run", "--rm", "--no-deps", "-T", service)


def check_mounts(home):
    # A replaced directory may still point to its previous inode on Docker Desktop. Resolve the object store's data
    # folder through the local Docker CLI before Compose uses it. It is the only folder any service mounts.
    source = home / "storage"
    validate(source)
    field = ("source=" + str(source)).replace('"', '""')
    call(
        "docker",
        "run",
        "--rm",
        "--pull=never",
        "--network=none",
        "--read-only",
        "--user",
        f"{os.getuid()}:{os.getgid()}",
        "--cap-drop=ALL",
        "--security-opt=no-new-privileges",
        "--mount",
        f'type=bind,"{field}",target=/run/storage,readonly',
        "--entrypoint",
        "/bin/sh",
        "daybyday-host:google",
        "-ec",
        "test -x /run/storage",
    )


def up():
    hostname = configured_tunnel(HOME)
    web = configured_web(HOME) if hostname else None
    prepare_storage(HOME)
    prepare_secrets(HOME)
    migrate()
    check_mounts(HOME)
    os.environ["DAY_MCP_HOSTNAME"] = hostname
    os.environ["DAY_WEB_HOSTNAME"] = web or ""
    os.environ["DAY_MCP_PORT"] = tunnel_port(HOME)
    compose("up", "-d", "--no-build", "app", include_tunnel=bool(hostname))
    wait_for_tls(HOME)
    if hostname:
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
        print("Cloudflare connector ready in Docker Compose.")
        show_tunnel_routes(hostname)


def require_current(conf):
    check(
        conf.get("format") == 2,
        "This release needs a new database. Read docs/operations/recovery.md before ./setup.sh --recreate.",
    )


def guided_start(args):
    check(sys.stdin.isatty() and sys.stdout.isatty(), "Use an interactive terminal for setup.")
    prepare_docker()
    existing = (HOME / "config.json").is_file()
    previous = load() if existing else None
    if existing and not args.recreate:
        require_current(previous)
        check(
            not args.owner or owner_address(args.owner) == read(HOME / "app/owner-email").decode(),
            "This installation already has a different owner.",
        )
        check(
            database_volume_exists(previous["project"]),
            "Database volume missing. Check the Docker context.",
        )
    selected = None
    if not existing or args.recreate:
        selected = owner_address(args.owner or input("Only permitted Gmail address > "))
    hostname = configured_tunnel(HOME) if existing else ""
    saved_web = configured_web(HOME) if existing else None
    web = "" if args.no_web else saved_web
    if hostname or args.cloudflare:
        if web is None:
            web = DEFAULT_WEB_HOSTNAME
        if web:
            print(f"Browser access through the tunnel will use https://{web}/.")
            print(
                "Check the Google redirect and Cloudflare route. Use --no-web for local sign-in only."
            )
        else:
            print("Browser access will stay local. MCP and Gmail can still use the tunnel.")
    if existing and args.recreate:
        archive = HOME.with_name(HOME.name + ".previous-" + previous["project"])
        check(not archive.exists() and not archive.is_symlink(), "An archive already exists.")
        check(
            database_volume_exists(previous["project"]),
            "Database volume missing. Check the Docker context before recreating.",
        )
        check(
            input("Start a fresh database and archive the previous configuration? Type RECREATE > ")
            == "RECREATE",
            "Cancelled.",
        )
    elif existing and not confirm("Publish this release and restart the running services?"):
        return
    connector = None
    if hostname:
        print("Reusing the saved Docker tunnel.")
    elif args.cloudflare:
        connector = (tunnel_hostname(input("Public MCP hostname > ").strip()), read_tunnel_token())
    # Finish staging and publication before stopping a running installation.
    HOME.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    with tempfile.TemporaryDirectory(dir=HOME.parent) as staging:
        ready = Path(staging) / "new"
        if selected:
            create_installation(ready, selected, HOME if existing else None)
            if web is not None:
                write(ready / "tunnel-web-hostname", web or "disabled")
        else:
            prepare_storage(HOME)
        build()
        if existing:
            check(
                load() == previous
                and configured_tunnel(HOME) == hostname
                and configured_web(HOME) == saved_web,
                "Installation changed. Retry.",
            )
            check(
                not (running_services() - {"postgres", "app", "backup", "tunnel"}),
                "Stop unexpected services before updating.",
            )
            compose("down", "--remove-orphans", include_tunnel=True)
            if args.recreate:
                HOME.rename(archive)
                print(
                    "Previous configuration archived beside DAY_HOME. Its database volume remains offline."
                )
        if selected:
            check(
                not HOME.exists() or not any(HOME.iterdir()), "Choose an empty installation folder."
            )
            ready.rename(HOME)
        elif web != saved_web:
            # Never overwrite a choice made while setup was building the images.
            if saved_web is None:
                write(HOME / "tunnel-web-hostname", web or "disabled")
            else:
                replace_private(HOME / "tunnel-web-hostname", "disabled")
        if connector:
            save_tunnel(*connector)
    load()
    show_certificate()
    up()


def backup():
    folder = HOME / "exports"
    if not folder.exists():
        make_dir(folder)
    validate(folder)
    name = "daybyday-" + time.strftime("%Y%m%d-%H%M%S", time.gmtime()) + ".dump"
    with tempfile.TemporaryDirectory(dir=folder) as tmp:
        output = Path(tmp) / name
        with output.open("xb") as stream:
            compose(
                "exec",
                "-T",
                "-u",
                "postgres",
                "postgres",
                "pg_dump",
                "--format=custom",
                "-d",
                "daybyday",
                stdout=stream,
            )
        with output.open("rb") as stream:
            compose(
                "exec",
                "-T",
                "-u",
                "postgres",
                "postgres",
                "pg_restore",
                "--list",
                stdin=stream,
                stdout=sp.DEVNULL,
            )
        # Attachments and backups are in the object store, so the export carries them too. The tar is made through the
        # S3 API, which is also how a move to another provider starts.
        store = Path(tmp) / (name.removesuffix(".dump") + ".store.tar")
        with store.open("xb") as stream:
            compose("run", "--rm", "--no-deps", "-T", "files", "--export-store", stdout=stream)
        with tarfile.open(store) as archive:
            archive.getnames()
        (folder / name).hardlink_to(output)
        (folder / store.name).hardlink_to(store)
    print("Private database and file export created in DAY_HOME/exports.", name, store.name)


def restore(dump, owner, store=None):
    # Never connect to an existing project or expose the restored database during inspection.
    check(not HOME.exists(), "Set DAY_HOME to a new directory outside any installation.")
    check(
        dump.is_absolute()
        and dump.is_file()
        and not dump.is_symlink()
        and dump.stat().st_uid == os.getuid()
        and dump.stat().st_mode & 0o777 == 0o600,
        "Choose a trusted, owner-only export with an absolute path.",
    )
    validate(dump.parent)
    check(
        store is None
        or (
            store.is_absolute()
            and store.is_file()
            and not store.is_symlink()
            and store.stat().st_uid == os.getuid()
            and store.stat().st_mode & 0o777 == 0o600
        ),
        "Choose a trusted, owner-only file export with an absolute path.",
    )
    owner = owner_address(owner)
    docker_ready()
    with tempfile.TemporaryDirectory(dir=HOME.parent) as staging:
        ready = Path(staging) / "restore"
        create_installation(ready, owner)
        project = json.loads(read(ready / "config.json"))["project"]
        settings(ready, project)
        check(not database_volume_exists(project), "Unexpected existing database.")
        try:
            compose("up", "-d", "--no-build", "--wait", "postgres")
            with dump.open("rb") as stream:
                compose(
                    "exec",
                    "-T",
                    "-u",
                    "postgres",
                    "postgres",
                    "pg_restore",
                    "--single-transaction",
                    "--exit-on-error",
                    "--dbname=daybyday",
                    stdin=stream,
                )
            migrate()
            if store:
                compose("up", "-d", "--no-build", "--wait", "storage")
                with store.open("rb") as stream:
                    compose(
                        "run", "--rm", "--no-deps", "-T", "files", "--import-store", stdin=stream
                    )
            compose("down")
            ready.rename(HOME)
        except BaseException:
            # Only this new, randomly named project's scratch volumes can be removed.
            compose("down", "--volumes")
            raise
    print("Restored a separate, stopped installation without credentials or a tunnel.")
    if not store:
        print("No file export was given, so attachments and backups were not restored.")
    show_certificate()


def command_parser():
    parser = argparse.ArgumentParser(prog="./daybyday")
    commands = parser.add_subparsers(dest="command", required=True)

    def command(name, summary, *, group=commands):
        return group.add_parser(name, help=summary, description=summary)

    start = command("start", "Install or update using Docker Compose.")
    start.add_argument(
        "--owner", help="Only Gmail account permitted to sign in and connect Google."
    )
    start.add_argument(
        "--cloudflare", action="store_true", help="Connect an existing named tunnel in Docker."
    )
    start.add_argument(
        "--no-web",
        action="store_true",
        help=f"Keep browser access local. With a connector it defaults to {DEFAULT_WEB_HOSTNAME}.",
    )
    start.add_argument(
        "--recreate", action="store_true", help="Archive the previous setup and use a new database."
    )
    for name, summary in {
        "doctor": "Verify local Docker and HTTPS.",
        "status": "Show Docker services.",
        "build": "Build release images.",
        "up": "Migrate and start.",
        "down": "Stop without deleting data.",
        "migrate": "Apply EF migrations and runtime grants.",
        "backup": "Export private PostgreSQL data and stored files.",
        "renew": "Renew local HTTPS.",
    }.items():
        command(name, summary)
    restore_command = command("restore", "Restore a trusted export offline into a new DAY_HOME.")
    restore_command.add_argument("--dump", type=Path, required=True)
    restore_command.add_argument(
        "--store", type=Path, help="The matching .store.tar export of attachments and backups."
    )
    restore_command.add_argument("--owner", required=True)
    add_tunnel_commands(command)
    google = command("google", "Manage the Google sign-in and integration client.").add_subparsers(
        dest="action", required=True
    )
    command(
        "configure",
        "Save the downloaded Web application client as environment settings.",
        group=google,
    ).add_argument("--client", type=Path, required=True)
    openai = command("openai", "Manage the one OpenAI Platform key.").add_subparsers(
        dest="action", required=True
    )
    configure = command(
        "configure", "Save the model and the key (entered at a hidden prompt).", group=openai
    )
    configure.add_argument("--model", required=True)
    configure.add_argument(
        "--reasoning", choices=["none", "minimal", "low", "medium", "high", "xhigh", "max"]
    )
    return parser


def main():
    os.umask(0o077)
    check(
        os.getuid() >= 500 and os.getuid() != 22017,
        "Run as a regular account with an unreserved UID.",
    )
    args = command_parser().parse_args()
    cmd = args.command
    if cmd in ("start", "restore"):
        validate(HOME, exists=False)
        HOME.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
        with (HOME.parent / (HOME.name + ".setup.lock")).open("a") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX)
            if cmd == "restore":
                return restore(args.dump, args.owner, args.store)
            return guided_start(args)
    if cmd == "build":
        docker_ready()
        return build()
    if cmd == "doctor":
        docker_ready()
        if not (HOME / "config.json").exists():
            return
    conf = load()
    require_current(conf)
    if cmd == "renew":
        return renew_certificate()
    local_docker()
    if cmd == "google":
        return configure_google(args.client)
    if cmd == "openai":
        return configure_openai(args.model, args.reasoning)
    if cmd == "tunnel":
        return tunnel(args)
    if cmd == "status":
        return compose("ps", "--all", include_tunnel=True)
    if cmd == "down":
        return compose("down", include_tunnel=True)
    if cmd == "doctor":
        return wait_for_tls(HOME)
    if cmd in ("up", "migrate"):
        check(
            database_volume_exists(conf["project"]),
            "Database volume missing. Check Docker context and see docs/operations/recovery.md.",
        )
        return up() if cmd == "up" else migrate()
    if cmd == "backup":
        return backup()


if __name__ == "__main__":
    try:
        main()
    except (EOFError, KeyboardInterrupt):
        sys.exit("Command interrupted.")
    except sp.CalledProcessError:
        sys.exit("Command interrupted. Check Docker, certificates and permissions.")
    except (OSError, ValueError, KeyError, TypeError):
        sys.exit("Read or configuration error. Check paths and permissions.")
