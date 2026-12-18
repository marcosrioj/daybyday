"""Round-trip a synthetic installation between two isolated, unpublished volumes."""

import os
import tempfile
from pathlib import Path

import cli


def drill(base):
    owner = "sample@gmail.com"
    source, destination = base / "source", base / "destination"
    cli.create_installation(source, owner)
    cli.HOME = source
    project = cli.load()["project"]
    cli.check(not cli.database_volume_exists(project), "Expected a new project.")
    try:
        cli.migrate()
        cli.backup()
        (dump,) = (source / "exports").glob("*.dump")
        cli.HOME = destination
        cli.restore(dump, owner)
        cli.check(cli.load()["project"] != project, "Restore reused the source project.")
        try:
            cli.check(not cli.running_services(), "Restore should be offline.")
            cli.check(not cli.configured_tunnel(destination), "Unexpected remote access.")
            cli.check(not any((destination / "mcp").iterdir()), "Unexpected key.")
            cli.check(not any((destination / "google").iterdir()), "Unexpected grant.")
            cli.check(not any((destination / "backups").iterdir()), "Unexpected Settings backup.")
            cli.migrate()
        finally:
            cli.compose("down", "--volumes")
    finally:
        cli.settings(source, project)
        cli.compose("down", "--volumes")
    print("Isolated backup, restore and repeat migration passed.")


if __name__ == "__main__":
    os.umask(0o077)
    cli.docker_ready()
    with tempfile.TemporaryDirectory(prefix=".daybyday-export-", dir=Path.home()) as folder:
        drill(Path(folder).resolve())
