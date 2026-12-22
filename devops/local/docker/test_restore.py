"""Round-trip a synthetic installation between two isolated, unpublished volumes."""

import io
import os
import tarfile
import tempfile
from pathlib import Path

import cli

KEY = "attachments/00000000000000000000000000000001/00000000000000000000000000000002"
CONTENT = b"synthetic attachment bytes"


def synthetic_tar():
    # A real file, because the child process reads it as its standard input.
    stream = tempfile.TemporaryFile()
    with tarfile.open(fileobj=stream, mode="w") as archive:
        item = tarfile.TarInfo(KEY)
        item.size = len(CONTENT)
        archive.addfile(item, io.BytesIO(CONTENT))
    stream.seek(0)
    return stream


def stored_files():
    with tempfile.TemporaryFile() as output:
        cli.compose("run", "--rm", "--no-deps", "-T", "files", "--export-store", stdout=output)
        output.seek(0)
        with tarfile.open(fileobj=output) as archive:
            return {
                m.name: archive.extractfile(m).read() for m in archive.getmembers() if m.isfile()
            }


def drill(base):
    owner = "sample@gmail.com"
    source, destination = base / "source", base / "destination"
    cli.create_installation(source, owner)
    cli.HOME = source
    project = cli.load()["project"]
    cli.check(not cli.database_volume_exists(project), "Expected a new project.")
    try:
        cli.migrate()
        cli.compose("up", "-d", "--no-build", "--wait", "storage")
        cli.compose(
            "run", "--rm", "--no-deps", "-T", "files", "--import-store", stdin=synthetic_tar()
        )
        cli.check(stored_files() == {KEY: CONTENT}, "The source store does not hold the sample.")
        cli.backup()
        (dump,) = (source / "exports").glob("*.dump")
        (store,) = (source / "exports").glob("*.store.tar")
        cli.HOME = destination
        cli.restore(dump, owner, store)
        cli.check(cli.load()["project"] != project, "Restore reused the source project.")
        try:
            cli.check(not cli.running_services(), "Restore should be offline.")
            cli.check(not cli.configured_tunnel(destination), "Unexpected remote access.")
            cli.check(not (destination / "day.env").exists(), "Unexpected owner settings.")
            cli.check(
                cli.read(destination / "app/vault-key") != cli.read(source / "app/vault-key"),
                "Restore reused the source vault key.",
            )
            cli.check(
                cli.read(destination / "app/storage-secret-key")
                != cli.read(source / "app/storage-secret-key"),
                "Restore reused the source store keys.",
            )
            cli.migrate()
            cli.compose("up", "-d", "--no-build", "--wait", "storage")
            cli.check(stored_files() == {KEY: CONTENT}, "The stored files were not restored.")
        finally:
            cli.compose("down", "--volumes")
    finally:
        cli.settings(source, project)
        cli.compose("down", "--volumes")
    print("Isolated backup, restore of the database and stored files, and repeat migration passed.")


if __name__ == "__main__":
    os.umask(0o077)
    cli.docker_ready()
    with tempfile.TemporaryDirectory(prefix=".daybyday-export-", dir=Path.home()) as folder:
        drill(Path(folder).resolve())
