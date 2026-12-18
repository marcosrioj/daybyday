"""Local-only DayByDay operator. Paths/config contain no user account tokens."""
import argparse
import base64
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


def validate(path, *, private=True, exists=True, empty=False):
    check(path.is_absolute() and path == path.resolve() and not path.is_relative_to(REPO)
          and not REPO.is_relative_to(path) and not any(ord(c) < 32 for c in str(path)),
          "Indique caminho absoluto canônico fora do repositório e sem links simbólicos.")
    for part in path.parts:
        check(not part.lower().startswith(("onedrive", "dropbox", "google drive",
                                           "googledrive", "icloud", "mobile documents")),
              "Use um diretório sem sincronização externa.")
    if exists or path.exists():
        check(path.is_dir(), "Pasta ausente ou inválida.")
        if private:
            check(path.stat().st_uid == os.getuid() and path.stat().st_mode & 0o777 == 0o700,
                  "A pasta privada deve ser do usuário e ter modo 0700.")
        if empty:
            check(not any(path.iterdir()), "Use uma pasta nova ou vazia.")


def make_dir(path):
    validate(path, exists=False, empty=True)
    path.mkdir(parents=True, mode=0o700, exist_ok=True)
    validate(path)


def separate(*paths):
    for index, path in enumerate(paths):
        for other in paths[index + 1:]:
            check(not path.is_relative_to(other) and not other.is_relative_to(path),
                  "Configuração, cópias e kit precisam de pastas separadas.")


def write(path, data):
    with path.open("xb") as file:
        file.write(data.encode() if isinstance(data, str) else data)
        file.flush()
        os.fsync(file.fileno())


def read(path):
    check(path.is_file() and not path.is_symlink() and path.stat().st_uid == os.getuid()
          and path.stat().st_mode & 0o777 == 0o600,
          f"Arquivo privado inválido ou ausente ({path.name}).")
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
                      DAY_GID=str(os.getgid()), DAY_RECIPIENT_ID=conf["recipient"])
    os.environ.pop("DAY_SOURCE", None)
    os.environ.pop("DAY_IDENTITY", None)
    os.environ.pop("DAY_PUBLIC", None)
    os.environ.pop("DAY_MIGRATOR", None)


def compose(*args, **options):
    return call("docker", "compose", "--env-file", "/dev/null",
                "--project-name", os.environ["DAY_PROJECT"],
                "-f", HERE / "compose.yml", *args, **options)


def load(home=HOME, *, incomplete=False):
    validate(home)
    conf = json.loads(read(home / "config.json"))
    check(re.fullmatch("daybyday-[a-f0-9]{16}", conf["project"]), "Projeto local inválido.")
    check(1 <= conf["hours"] <= 168, "Intervalo inválido.")
    if not incomplete:
        check(not (home / "restoring").exists(), "Recuperação incompleta. Não inicie esta instalação.")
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
          "Use Docker local por socket Unix. Contextos remotos estão bloqueados.")
    os.environ.pop("DOCKER_CONTEXT", None)
    os.environ["DOCKER_HOST"] = endpoint
    os.environ.pop("BUILDX_BUILDER", None)


def docker_ready():
    local_docker()
    check(os.getuid() != 0, "Execute como usuário local sem privilégios.")
    check(platform.machine().lower() in ("arm64", "aarch64", "amd64", "x86_64"),
          "Arquitetura não suportada.")
    call("docker", "compose", "version")
    info = json.loads(call("docker", "info", "--format", "{{json .SecurityOptions}}", capture=True))
    check(not any("rootless" in item for item in info),
          "Mapeamento UID rootless não validado. Não amplie permissões. Use Docker Desktop "
          "ou Engine com UID correspondente.")
    version = call("docker", "version", "--format", "{{.Server.Version}} {{.Server.Arch}}", capture=True)
    print(version.decode().strip())
    check(int(version.split(b".")[0]) >= 28, "Use Docker Engine 28 ou superior.")


def enough(path):
    free = shutil.disk_usage(path).free
    print(f"Espaço livre na pasta de cópias: {free // (1024**2)} MiB")
    check(free > 64 * 1024**2, "Espaço insuficiente.")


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
    check(kit.parent.is_dir(), "Monte a mídia de recuperação. A pasta pai do kit deve existir.")
    for directory in (home, backups, kit):
        validate(directory, exists=False, empty=True)
    check(1 <= hours <= 168, "Escolha um intervalo de 1 a 168 horas.")
    for directory in (home, backups, kit):
        make_dir(directory)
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


def confirm_kit(kit, home):
    validate(kit, exists=False, empty=True)
    check(kit.parent.is_dir(), "Monte a mídia cifrada primeiro. A pasta pai do kit deve existir.")
    active = next(path for path in (home, *home.parents) if path.exists())
    location = kit if kit.exists() else kit.parent
    if location.stat().st_dev == active.stat().st_dev:
        print("ATENÇÃO. A pasta do kit está no mesmo sistema de arquivos da instalação.")
        print("Confira a montagem antes de prosseguir. O kit precisa ficar em mídia cifrada externa.")
        check(sys.stdin.isatty() and input("Digite MIDIA EXTERNA para confirmar a mídia: ") == "MIDIA EXTERNA",
              "Configuração cancelada antes de gravar o kit.")


def setup(args):
    if (HOME / "config.json").exists():
        conf = load()
        check(args.backups is None or str(args.backups) == conf["backups"],
              "A pasta já está fixada. Nenhuma alteração.")
        validate(Path(conf["backups"]))
        print("Instalação existente preservada.")
        return
    check(args.kit and sys.stdin.isatty() and sys.stdout.isatty(),
          "Use um terminal interativo e indique --kit /pasta/externa/nova.")
    confirm_kit(args.kit, HOME)
    docker_ready()
    build()
    secret = prepare(HOME, args.backups or DEFAULT_BACKUPS, args.kit, args.hours)
    print("Prova de posse de uso único. Guarde temporariamente em seu gerenciador de senhas.")
    print(secret)
    print("Leia o arquivo key do kit ao criar o cofre. Desconecte o kit em seguida.")
    print("Impressão SHA-256 da chave de verificação do backup. Guarde em separado.")
    print(sha(read(args.kit / "verify.pem")))
    print("Confirme a impressão digital e confie na CA local conforme o guia de operação.")
    print(HOME / "app/ca.crt")
    print(openssl("x509", "-in", HOME / "app/ca.crt", "-fingerprint", "-sha256", "-noout").decode())
    check_mount()


def build():
    # No secret exists in the Docker build context. Compose requires valid
    # substitutions even for commands that cannot mount these placeholders.
    settings(HOME, {"project": "daybyday-build", "hours": 6,
                    "backups": str(DEFAULT_BACKUPS), "recipient": "none"})
    compose("build", "postgres", "app", "backup")


def port_free():
    try:
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 7443))
            return True
    except OSError:
        return False


def wait_for_tls(home):
    context = ssl.create_default_context(cafile=str(home / "app/ca.crt"))
    for _ in range(30):
        client = http.client.HTTPSConnection("localhost", 7443, timeout=2, context=context)
        try:
            client.request("GET", "/api/session")
            response = client.getresponse()
            if response.status == 200 and type(json.loads(response.read(4096)).get("initialized")) is bool:
                return
        except ssl.SSLCertVerificationError:
            raise SystemExit("Certificado inesperado. Confira a instalação e a porta 7443.")
        except (OSError, http.client.HTTPException, ValueError, AttributeError):
            pass
        finally:
            client.close()
        time.sleep(1)
    raise SystemExit("O Portal não respondeu em HTTPS. Confira status, certificado e publicação local da porta 7443.")


def doctor():
    print(platform.system(), platform.machine(), platform.python_version(), flush=True)
    call("openssl", "version")
    print("127.0.0.1:7443", "livre" if port_free() else "ocupada ou restrita", flush=True)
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
              "Destinatário inconsistente.")
    else:
        print("Instalação ainda não configurada.", flush=True)
    docker_ready()
    if configured:
        compose("--profile", "tools", "config", "-q")
        check_mount()
        print("Montagem privada e leitura pelo aplicativo confirmadas.")


def migrate():
    compose("up", "-d", "--wait", "--no-build", "postgres")
    compose("run", "--rm", "--no-deps", "-T", "migrate")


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
        check(file.is_file() and not file.is_symlink(), "Par inválido ou incompleto.")
    check(sha(read(args.kit / "verify.pem")) == read(args.kit / "verify.sha256").decode(),
          "Fingerprint do kit incorreto.")
    recovery_key = read(args.kit / "key").strip()
    raw = base64.b64decode(recovery_key, validate=True)
    check(len(raw) == 32, "Kit inválido.")
    password = None
    if args.promote:
        check(args.new_home and args.new_kit and args.backups and sys.stdin.isatty(),
              "A promoção exige --new-home, --new-kit, --backups e terminal interativo.")
        separate(source, args.kit, args.new_home, args.new_kit, args.backups)
        confirm_kit(args.new_kit, args.new_home)
        if (HOME / "config.json").exists():
            installed = load()
            separate(HOME, Path(installed["backups"]), args.new_home, args.new_kit, args.backups)
        check(input("Digite o ID para confirmar a promoção em instalação nova: ") == identifier,
              "Cancelado.")
        password = getpass.getpass("Nova frase do proprietário: ")
        check(16 <= len(password.strip()) <= 256 and len(set(password)) >= 6,
              "Use 16 a 256 caracteres e pelo menos seis caracteres distintos.")
        check(password == getpass.getpass("Repita a frase: "), "As frases não conferem.")
    docker_ready()
    try:
        call("docker", "image", "inspect", "--format", "{{.Id}}",
             IMAGE, "daybyday-host:local", "daybyday-postgres:local",
             stderr=sp.DEVNULL, capture=True)
    except sp.CalledProcessError:
        build()
    with tempfile.TemporaryDirectory(prefix="day-recovery-") as tmp:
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
                print("Nova instalação pronta, serviços desligados. Selecione DAY_HOME e instale a nova CA.")
            print("Restauração e abertura do cofre verificadas.")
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
    check(sys.stdin.isatty(), "Use um terminal interativo.")
    validate(kit)
    docker_ready()

    def running(service):
        return compose("ps", "--status", "running", "--services", service, capture=True).strip()

    def require_stopped():
        check(not running("app"), "Pare a instalação com ./daybyday down antes de trocar a chave.")

    require_stopped()
    database_was_running = bool(running("postgres"))
    try:
        compose("up", "-d", "--wait", "--no-build", "postgres")
        result = compose("run", "--rm", "--no-deps", "-T", "backup", "fresh", capture=True)
        identifier = uuid.UUID(result.decode().strip())
        print("Cópia prévia", identifier)
        recovery(argparse.Namespace(id=identifier, source=None, kit=kit, promote=False, dry_run=True))
        load()
        require_stopped()
        phrase = getpass.getpass("Frase atual do proprietário para autorizar a rotação: ")
        recovery_key = read(kit / "key").strip()
        maintain(HOME, "--rotate-key",
                 str(identifier).encode() + b"\n" + phrase.encode() + b"\n" + recovery_key + b"\n")
        print("Chave de dados renovada. Gere outra cópia depois de reiniciar.")
    finally:
        load()
        if not database_was_running and not running("app"):
            compose("stop", "postgres")


def main():
    os.umask(0o077)
    check(os.getuid() != 0, "Execute como usuário local sem privilégios.")
    parser = argparse.ArgumentParser(prog="./daybyday")
    commands = parser.add_subparsers(dest="command", required=True)
    for command in ("doctor", "up", "down", "status", "lock", "backup", "renew", "build"):
        commands.add_parser(command)
    retention = commands.add_parser("retention")
    for label, default in (("days", 7), ("weeks", 4), ("months", 6)):
        retention.add_argument("--" + label, type=int, default=default)
    commands.add_parser("verify").add_argument("id", type=uuid.UUID)
    commands.add_parser("rotate-key").add_argument("--kit", type=Path, required=True)
    start = commands.add_parser("setup")
    start.add_argument("--kit", type=Path)
    start.add_argument("--backups", type=Path)
    start.add_argument("--hours", type=int, default=6)
    restore = commands.add_parser("restore")
    mode = restore.add_mutually_exclusive_group(required=True)
    mode.add_argument("--dry-run", action="store_true")
    mode.add_argument("--promote", action="store_true")
    restore.add_argument("id", type=uuid.UUID)
    restore.add_argument("--kit", type=Path, required=True)
    restore.add_argument("--from", dest="source", type=Path)
    for arg in ("new-home", "new-kit", "backups"):
        restore.add_argument("--" + arg, type=Path)
    args = parser.parse_args()
    cmd = args.command
    if cmd == "build":
        docker_ready()
        return build()
    if cmd == "doctor":
        return doctor()
    if cmd == "setup":
        return setup(args)
    if cmd == "restore":
        return recovery(args)
    conf = load(incomplete=cmd in ("status", "down"))
    local_docker()
    if cmd == "up":
        validate(Path(conf["backups"]))
        check_mount()
        migrate()
        compose("up", "-d", "--no-build", "app", "backup")
        wait_for_tls(HOME)
        print("https://localhost:7443")
    elif cmd == "down":
        compose("down")
    elif cmd == "status":
        compose("ps", "--all")
        verified = [json.loads(read(path))["utc"] for path in HOME.glob("verified-*")]
        print("Último ensaio local", max(verified, default="pendente"))
        if compose("ps", "--status", "running", "--services", "postgres", capture=True).strip():
            compose("run", "--rm", "--no-deps", "-T", "backup", "status")
    elif cmd == "lock":
        compose("run", "--rm", "--no-deps", "-T", "recovery", "lock")
    elif cmd == "rotate-key":
        rotate(args.kit)
    elif cmd == "renew":
        check(sys.stdin.isatty() and input("Substituir a CA e o certificado local? Digite RENOVAR: ")
              == "RENOVAR", "Cancelado.")
        issue(HOME / "app")
        print("Remova a confiança anterior, instale a nova CA e reinicie o aplicativo.")
    elif cmd == "retention":
        ids = [json.loads(read(path))["id"] for path in HOME.glob("verified-*")]
        limits = (args.days, args.weeks, args.months)
        check(all(1 <= limit <= 3650 for limit in limits), "Use limites entre 1 e 3650.")
        compose("run", "--rm", "--no-deps", "-T", "backup", "retention", *map(str, limits), *ids)
    elif cmd == "verify":
        compose("run", "--rm", "--no-deps", "-T", "backup", "verify", str(args.id))
    elif cmd == "backup":
        compose("run", "--rm", "--no-deps", "-T", "backup", "request")


if __name__ == "__main__":
    try:
        main()
    except sp.CalledProcessError:
        sys.exit("Comando interrompido. Confira o Docker, os certificados e as permissões.")
    except (OSError, ValueError, KeyError, TypeError):
        sys.exit("Falha de leitura ou configuração. Confira os caminhos e as permissões.")
