"""Local backup, restore and database permission utilities."""

import base64
import contextlib
import datetime as dt
import fcntl
import hashlib
import json
import os
import shutil
import stat
import subprocess as sp
import sys
import tempfile
import time
import uuid
from pathlib import Path

ROOT = Path(os.getenv("DAY_BACKUPS", "/backups"))
CONFIG = Path(os.getenv("DAY_CONFIG", "/run/day"))
KIT = Path(os.getenv("DAY_KIT", "/kit"))
SCHEMAS = ("security", "planning", "automation", "operations")
TRANSIENT = ("planning.outbox", "security.mcp_grants", "operations.locks", "operations.backups")
EXCLUDE = (
    *TRANSIENT,
    *(f"{schema}.{table}" for schema in SCHEMAS for table in ("migrations", "ef_migrations")),
)
MIGRATIONS = {name: 1 for name in SCHEMAS}


def require(condition):
    if not condition:
        raise ValueError("validation failed")


def sha(data):
    return hashlib.sha256(data).hexdigest()


def regular(path):
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    if not stat.S_ISREG(os.fstat(fd).st_mode):
        os.close(fd)
        raise ValueError("regular file required")
    return os.fdopen(fd, "rb")


def run(*argv, data=None):
    return sp.run(
        argv, input=data, stdout=sp.PIPE, stderr=sp.DEVNULL, check=True, timeout=60
    ).stdout.strip()


def sql(query):
    return run("psql", "-XAtqw", "-v", "ON_ERROR_STOP=1", "-c", query).decode()


def versions():
    major = int(sql("show server_version_num")) // 10000
    for exe in ("pg_dump", "pg_restore"):
        require(run(exe, "--version").split()[2].split(b".")[0] == str(major).encode())
    for name, version in MIGRATIONS.items():
        require(sql(f"select max(version) from {name}.migrations") == str(version))
    return major


@contextlib.contextmanager
def database():
    # Passwords are hex, never passed as flags, Docker env values or log data.
    with tempfile.NamedTemporaryFile() as file:
        secret = (CONFIG / "database").read_text().strip()
        require(secret.isalnum())
        file.write(f"*:*:*:{os.environ['PGUSER']}:{secret}\n".encode())
        file.flush()
        os.environ["PGPASSFILE"] = file.name
        os.environ["PGCONNECT_TIMEOUT"] = "5"
        yield


def pipe(source, sink, *, stdin=sp.DEVNULL, stdout=sp.DEVNULL):
    with sp.Popen(source, stdin=stdin, stdout=sp.PIPE, stderr=sp.DEVNULL) as producer:
        try:
            with sp.Popen(
                sink, stdin=producer.stdout, stdout=stdout, stderr=sp.DEVNULL
            ) as consumer:
                # Close the parent's reference so SIGPIPE reaches the producer.
                producer.stdout.close()
                try:
                    exit_code = consumer.wait(1800)
                finally:
                    if consumer.poll() is None:
                        consumer.kill()
            require(producer.wait(60) == 0 and exit_code == 0)
        finally:
            if producer.poll() is None:
                producer.kill()


def digest(stream):
    stream.seek(0)
    result = hashlib.sha256()
    while block := stream.read(1024 * 1024):
        result.update(block)
    stream.seek(0)
    return result.hexdigest()


def verify_signature(payload, signature, public):
    with tempfile.NamedTemporaryFile() as file:
        file.write(signature)
        file.flush()
        run("openssl", "dgst", "-sha256", "-verify", public, "-signature", file.name, data=payload)


def publish(temp, final):
    # The sole writer holds a lock. Refuse to overwrite a finalized file.
    require(not os.path.lexists(final))
    os.rename(temp, final)
    directory = os.open(ROOT, os.O_RDONLY | os.O_DIRECTORY)
    try:
        os.fsync(directory)
    finally:
        os.close(directory)


def utc():
    return dt.datetime.now(dt.timezone.utc)


def dump_encrypted(output, recipient):
    dump = [
        "pg_dump",
        "-w",
        "-Fc",
        "--data-only",
        "--no-owner",
        "--no-privileges",
        "--no-large-objects",
        *(f"--schema={name}" for name in SCHEMAS),
        *(f"--exclude-table-data={name}" for name in EXCLUDE),
    ]
    pipe(dump, ["age", "-r", recipient.decode()], stdout=output)
    output.flush()
    os.fsync(output.fileno())
    return os.fstat(output.fileno()).st_size


def write_signed_manifest(path, payload):
    # ECDSA signatures are binary. Do not strip bytes from them.
    signature = sp.run(
        ["openssl", "dgst", "-sha256", "-sign", CONFIG / "sign.pem"],
        input=payload,
        stdout=sp.PIPE,
        stderr=sp.DEVNULL,
        check=True,
        timeout=10,
    ).stdout
    verify_signature(payload, signature, CONFIG / "verify.pem")
    with path.open("x") as output:
        json.dump(
            {
                "payload": base64.b64encode(payload).decode(),
                "signature": base64.b64encode(signature).decode(),
            },
            output,
        )
        output.flush()
        os.fsync(output.fileno())


def create(identifier):
    major = versions()
    require(sql("select count(*) from security.owner") == "1")
    recipient = (CONFIG / "recipient").read_bytes().strip()
    key_id = sha(recipient)
    require(key_id == os.environ["DAY_RECIPIENT_ID"])
    require(shutil.disk_usage(ROOT).free > 64 * 1024**2)
    archive = ROOT / f".{identifier}.partial"
    metadata = ROOT / f".{identifier}.signing"
    try:
        with archive.open("xb+") as output:
            size = dump_encrypted(output, recipient)
            require(size > 128 and versions() == major)
            record = {
                "id": identifier,
                "format": 1,
                "sha256": digest(output),
                "size": size,
                "createdUtc": utc().isoformat(),
                "postgres": major,
                "migrations": MIGRATIONS,
                "keyId": key_id,
            }
        payload = json.dumps(record, separators=(",", ":")).encode()
        write_signed_manifest(metadata, payload)
        # Readers only accept a backup after the manifest appears.
        publish(archive, ROOT / f"{identifier}.age")
        publish(metadata, ROOT / f"{identifier}.json")
        return size
    finally:
        archive.unlink(missing_ok=True)
        metadata.unlink(missing_ok=True)


def unique_object(pairs):
    value = dict(pairs)
    require(len(value) == len(pairs))
    return value


def manifest(identifier, trust):
    with regular(ROOT / f"{identifier}.json") as file:
        require(os.fstat(file.fileno()).st_size < 8192)
        record = json.load(file, object_pairs_hook=unique_object)
    require(set(record) == {"payload", "signature"})
    payload = base64.b64decode(record["payload"], validate=True)
    signature = base64.b64decode(record["signature"], validate=True)
    verify_signature(payload, signature, trust / "verify.pem")
    data = json.loads(payload, object_pairs_hook=unique_object)
    require(
        set(data)
        == {"id", "format", "sha256", "size", "createdUtc", "postgres", "migrations", "keyId"}
    )
    require(data["id"] == identifier and data["format"] == 1)
    require(data["migrations"] == MIGRATIONS and data["size"] > 128)
    require(dt.datetime.fromisoformat(data["createdUtc"]).utcoffset() == dt.timedelta())
    return data


def restore_archive(source, data):
    # Freeze verified ciphertext, including against in-place changes.
    with tempfile.TemporaryFile() as copy:
        shutil.copyfileobj(source, copy)
        require(digest(copy) == data["sha256"] and versions() == data["postgres"])
        require(sql("select count(*) from security.owner") == "0")
        pipe(
            ["age", "-d", "-i", KIT / "identity"],
            [
                "pg_restore",
                "-w",
                "--exit-on-error",
                "--single-transaction",
                "--data-only",
                "--no-owner",
                "--no-privileges",
                "--dbname",
                os.environ["PGDATABASE"],
            ],
            stdin=copy,
        )
        require(versions() == data["postgres"])
        require(sql("select count(*) from pg_constraint where not convalidated") == "0")
        require(sql("select count(*) from security.owner") == "1")
        for table in TRANSIENT:
            require(sql(f"select count(*) from {table}") == "0")
        print("planning.items", sql("select count(*) from planning.items"))


def checked(identifier, restore=False):
    trust = KIT if restore else CONFIG
    data = manifest(identifier, trust)
    expected = (
        sha(run("age-keygen", "-y", KIT / "identity"))
        if restore
        else os.environ["DAY_RECIPIENT_ID"]
    )
    require(expected == data["keyId"])
    with regular(ROOT / f"{identifier}.age") as source:
        require(os.fstat(source.fileno()).st_size == data["size"])
        if restore:
            restore_archive(source, data)
        else:
            require(digest(source) == data["sha256"])
    return data["size"]


@contextlib.contextmanager
def exclusive(wait=False):
    fd = os.open(
        ROOT / ".lock",
        os.O_APPEND | os.O_CREAT | os.O_WRONLY | os.O_NOFOLLOW | os.O_NONBLOCK,
        0o600,
    )
    with os.fdopen(fd, "a") as lock:
        require(stat.S_ISREG(os.fstat(fd).st_mode))
        fcntl.flock(lock, fcntl.LOCK_EX if wait else fcntl.LOCK_EX | fcntl.LOCK_NB)
        yield


def tick():
    with exclusive():
        if sql("select count(*) from security.owner") == "0":
            return
        hours = int(os.getenv("BACKUP_HOURS", "6"))
        require(1 <= hours <= 168)
        overdue = sql(f"""select not exists(select from operations.backups
              where status='completed' and completed_utc > now() - interval '{hours} hours')
              and not exists(select from operations.backups
              where requested_utc > now() - interval '10 minutes' and status='failed')""")
        if overdue == "t":
            sql("""insert into operations.backups(id) select gen_random_uuid()
                   where not exists(select from operations.backups where status in ('queued','running'))""")
        row = sql("""select id,status from operations.backups
                     where status in ('queued','running')
                     order by status desc,requested_utc,id limit 1""")
        if not row:
            return
        value, state = row.split("|")
        identifier = str(uuid.UUID(value))
        sql(f"update operations.backups set status='running' where id='{identifier}'")
        process(identifier, state == "queued")


def process(identifier, create_file):
    try:
        if create_file:
            create(identifier)
        # Recover completed publication after a crash, never overwrite it.
        size = checked(identifier)
    except Exception:
        sql(f"""update operations.backups set status='failed',error='backup_failed',
                completed_utc=now() where id='{identifier}'""")
        raise
    sql(f"""update operations.backups set status='completed',size_bytes={size},
            completed_utc=now() where id='{identifier}'""")


def retained(entries, now, proven, days=7, weeks=4, months=6):
    keep = set(proven)
    week_buckets, month_buckets = set(), set()
    for stamp, identifier in sorted(entries, reverse=True):
        require(stamp <= now)
        if stamp >= now - dt.timedelta(days=days):
            keep.add(identifier)
        for key, limit, buckets in (
            (stamp.isocalendar()[:2], weeks, week_buckets),
            ((stamp.year, stamp.month), months, month_buckets),
        ):
            if len(buckets) < limit and key not in buckets:
                keep.add(identifier)
                buckets.add(key)
    return keep


def main(argv):
    os.umask(0o077)
    cmd = argv[0] if argv else "worker"
    if cmd == "verify":
        print("OK", checked(str(uuid.UUID(argv[1]))))
        return
    if cmd == "retention":
        entries = []
        for path in ROOT.glob("*.json"):
            key = str(uuid.UUID(path.stem))
            checked(key)
            entries.append((dt.datetime.fromisoformat(manifest(key, CONFIG)["createdUtc"]), key))
        limits = [int(value) for value in argv[1:4]]
        require(len(limits) == 3 and all(1 <= value <= 3650 for value in limits))
        keep = retained(entries, utc(), argv[4:], *limits)
        print("SIMULATION", sorted(key for _, key in entries if key not in keep))
        return
    with database():
        if cmd == "permissions":
            require(len(argv) == 1 and os.environ["PGUSER"] == "migrator")
            run("psql", "-Xqw", "-v", "ON_ERROR_STOP=1", "-f", "/opt/day/permissions.sql")
        elif cmd == "worker":
            while True:
                try:
                    tick()
                except BlockingIOError:
                    pass
                except Exception:
                    print("backup_failed", flush=True)
                time.sleep(10)
        elif cmd == "status":
            print(
                sql("""select id,requested_utc,status,size_bytes from operations.backups
                         order by requested_utc desc,id limit 5""")
            )
        elif cmd == "fresh":
            # Offline maintenance must use the exact backup taken after shutdown.
            with exclusive(wait=True):
                value = sql(
                    "insert into operations.backups(id,status) values(gen_random_uuid(),'running') returning id"
                )
                identifier = str(uuid.UUID(value))
                process(identifier, True)
                print(identifier)
        elif cmd == "request":
            # An empty result tells the CLI that the owner has not created the vault yet.
            print(
                sql("""insert into operations.backups(id) select gen_random_uuid()
                         where exists(select from security.owner) returning id""")
            )
        elif cmd == "lock":
            sql("insert into operations.locks default values")
        elif cmd == "tick":
            tick()
        elif cmd == "restore":
            checked(str(uuid.UUID(argv[1])), restore=True)
        else:
            raise ValueError()


if __name__ == "__main__":
    try:
        main(sys.argv[1:])
    except Exception:
        sys.exit("operation_failed")
