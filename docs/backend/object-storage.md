# Object storage for attachments and backups

The application keeps no attachment or backup on its own disk. Both live in an S3-compatible object store, so the host can be replaced without carrying files with it, and the store can later be Amazon S3, an S3-compatible service or (through a small adapter) Azure Blob Storage. The owner sees what the store holds in **Admin → Storage** ([the Admin guide](../operations/admin.md#storage)).

## What is stored

| Area          | Key                                                                | Written by                                                                                                         |
| ------------- | ------------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------ |
| `attachments` | `attachments/<user>/<attachment>`                                  | [AttachmentStore](../../dotnet/DayByDay.Planning.Business.TaskItem/Persistence/AttachmentStore.cs) (tasks, events) |
| `backups`     | `backups/<user>/<archive>/backup.daybyday.json` and `summary.json` | [BackupFiles](../../dotnet/DayByDay.Operations.Business.Backup/Persistence/BackupFiles.cs)                         |

- `<user>` is the user's ID without dashes. The owner and every member have a prefix of their own, so a request can only name keys under its own user ([AttachmentKeys](../../dotnet/DayByDay.Planning.Common.Persistence/Storage/AttachmentKeys.cs), [BackupKeys](../../dotnet/DayByDay.Operations.Business.Backup/Persistence/BackupKeys.cs)). The client never supplies a key: it names an attachment or archive ID and the server derives the key.
- A key holds only `A-Za-z0-9._-` and `/`, at most 512 characters, and starts with a known root (`attachments/`, `backups/` or `private/`) ([ObjectKeys](../../dotnet/DayByDay.Common.Infrastructure.Storage/ObjectKeys.cs)). Anything else is refused before it reaches the provider, so a hostile name cannot walk out of the bucket.
- A backup is two objects. The data is written first and `summary.json` (the index) last. An archive without its index is not listed and `Sweep` removes it, so a crash between the two writes never shows a half archive.
- The database row of an attachment keeps its metadata and `storage_key` and a SHA-256 of the bytes. A check constraint (`attachments_bytes_in_one_place`) says the bytes are in the database (`content`, rows written before the store existed) or in the store (`storage_key`), never both and never neither. A read verifies the hash.
- The 10 MB attachment limit and the 32 MiB archive limit are unchanged.

What is **not** in the store: the private files that hold secrets and sign-in state (`DAY_HOME/google`, `mcp`, `openai`, the Gmail state of each user and `user-grants.key`). Those still sit on the host's disk and are open work in the [remaining work](../future/README.md). The key that encrypts Google grants and OpenAI keys should stay a host secret even after they move: a store breach would otherwise carry the key with the data it protects. [IPrivateFiles](../../dotnet/DayByDay.Common.Infrastructure.Storage/Abstractions/IPrivateFiles.cs) and `ObjectPrivateFiles` (a write-through cache over `private/`) exist for that move and nothing uses them yet.

## How the code reaches the store

One interface, [IObjectStore](../../dotnet/DayByDay.Common.Infrastructure.Storage/Abstractions/IObjectStore.cs), with seven operations: `Put`, `Get`, `Exists`, `Delete`, `List(prefix)`, `DeletePrefix(prefix)` and `Status()`. Features depend on it and never on a provider SDK. The project `DayByDay.Common.Infrastructure.Storage` has three implementations:

- `S3ObjectStore` (AWSSDK.S3) for every S3-compatible service. It uses path-style addressing for a custom endpoint, sends checksums only when a request needs them (so providers that predate the newer checksum headers still accept it) and creates the bucket on first use. A provider failure answers `storage_unavailable` (503) and never carries the endpoint, a key or a raw provider response.
- `UnavailableObjectStore` when no keys are set. Every call answers `storage_unavailable`, so an installation without a store starts and says so instead of writing files elsewhere.
- `MemoryObjectStore` for tests (it can be switched to "down" to rehearse an outage).

Reads and writes of one record are not wrapped in a database transaction with the store, so the order matters: an attachment's bytes are written before its row is inserted (a failed insert removes the object again), and a deleted row's object is removed after the delete commits. A crash leaves at worst an unreferenced object, which **Sweep** removes. It never leaves a row that names a missing object. A read that finds the object missing, or its size or SHA-256 different from the row, answers `attachment_unavailable` (503) instead of returning the wrong bytes.

## Configure it

The settings belong to the installation, not to Admin, because the endpoint and keys decide who can read every file.

| Variable                                            | Default     | Meaning                                                                                     |
| --------------------------------------------------- | ----------- | ------------------------------------------------------------------------------------------- |
| `DAY_STORAGE_ENDPOINT`                              | none        | `http(s)://host:port` of an S3-compatible service. Leave empty for Amazon S3.               |
| `DAY_STORAGE_BUCKET`                                | `daybyday`  | Bucket name (3 to 63 lower-case letters, digits, `-` or `.`).                               |
| `DAY_STORAGE_REGION`                                | `us-east-1` | Signing region.                                                                             |
| `DAY_STORAGE_ACCESS_KEY` / `DAY_STORAGE_SECRET_KEY` | none        | The credentials. Either name can end in `_FILE` to read the key from a mounted secret file. |
| `DAY_STORAGE_PATH_STYLE`                            | on          | `0` switches to virtual-hosted addressing (what Amazon S3 prefers).                         |

Compose sets the endpoint to the bundled service and mounts the two key files. Nothing else about the store is configurable from the browser, and no screen or log shows a key.

## The bundled store

The Compose project runs a `storage` service built from the last upstream release of MinIO (`RELEASE.2025-10-15T17-29-55Z`). MinIO's upstream repository is archived and no longer publishes an official image, and this installation does not pull third-party rebuilds of it. [Storage.Dockerfile](../../devops/local/docker/Storage.Dockerfile) therefore builds an unmodified copy from the upstream source with a pinned Go image and a pinned Alpine base. MinIO is AGPL-3.0: the service is unmodified, is reached only through the S3 API, and the Dockerfile names the exact source tag. Because the source is archived it gets no new fixes, which is the reason the service is kept off the internet and the app speaks only the S3 API: replacing it is a configuration change.

- **Isolation.** The service has no published port and sits on an `internal` Compose network that only the app and the one-shot `files` tool join, so it cannot reach out and nothing outside the project can reach it. The console and update checks are off, and the container is read-only, runs as the installation's user, drops all capabilities and has no new privileges, like the other private services.
- **Data and keys.** Objects are under `DAY_HOME/storage`. The access and secret keys (20 and 40 random hex characters) are created on first start in `DAY_HOME/app/storage-access-key` and `storage-secret-key`, mode `0600`, and mounted into the service and the app. Before it starts the stack, `./daybyday` checks that the storage folder is private to the installing user and that both key files exist and are not empty, using the same read-only mount check as the other private folders.
- **Start order.** The app waits for the store to be healthy, so a normal start never answers `storage_unavailable`.

## Upgrade from files and database bytes

Earlier releases kept backups in `DAY_HOME/backups` and attachment bytes in the database. `./daybyday up` (and `start`) runs one step, once, recorded by the `DAY_HOME/imported` marker, that copies both into the store:

1. Backups are read from the old folder (mounted read-only), their digests and sizes are checked, the data object is written, then the index, and the stored copy is read back and compared. An archive that fails any check is skipped and reported, and an archive already indexed in the store is skipped, so the step can run again.
2. Attachment bytes in the database are moved by the same logic as **Admin → Storage → Move**: copy, read back, compare the hash and only then clear `content` and set `storage_key`.

The marker is written only when nothing failed, so a failed copy stops startup and is tried again on the next start. The old `backups/` folder and the database bytes are **not** deleted by the step. After checking Admin → Storage the owner removes the folder; the database `content` column is already empty for moved rows. A new installation writes the marker with the value `new` and imports nothing.

The step runs the application's own offline switch: `dotnet DayByDay.Api.Host.dll --import-files` (the `files` Compose service). It is the only way a host process touches the old folder, and it never accepts a path from the browser.

## Move to another provider

The application cannot tell one S3 service from another, so moving is configuration plus a copy of the objects:

1. `./daybyday backup` writes a database dump **and** `daybyday-<time>.store.tar`, a tar of every object (made through the S3 API from the running store, verified as a readable tar).
2. Set `DAY_STORAGE_ENDPOINT`, bucket, region and keys for the new service (for Amazon S3: no endpoint, the region of the bucket, `DAY_STORAGE_PATH_STYLE=0`).
3. Run the `files` tool with `--import-store` and the tar on standard input. It stores only regular files whose names are valid keys under the known roots, at most 256 MiB each, reads each one back and exits with an error if any entry was refused (a name such as `../outside` is refused and nothing else changes).
4. Open **Admin → Storage** and check the counts, then restart the app.

`./daybyday restore --dump <dump> --owner <email> --store <tar>` rebuilds a separate stopped installation from the pair. Without `--store` it says the attachments and backups were not restored, because a database dump alone no longer carries them.

For **Azure Blob Storage** the store needs an adapter: add one class that implements `IObjectStore` for the Azure SDK and register it in `AddObjectStorage`. Alternatively use an S3-compatible gateway in front of Blob Storage. Neither is built here, and no Azure account has been used.

## Verify

- `ObjectStoreContract` ([tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Storage)) is one set of checks that runs against the memory store on every build and against a real S3 service when the three variables `DAY_TEST_S3_ENDPOINT`, `DAY_TEST_S3_ACCESS_KEY` and `DAY_TEST_S3_SECRET_KEY` are set. It covers a 12 MB object, listing past 1,000 keys, a wrong secret, a closed endpoint and the private-file facade. Run it against the bundled service with a disposable container (see [local verification](../quality/local-verification.md#object-store)).
- `LegacyBackupImportTests` check the import of the earlier backup folder, `StoreArchiveTests` the tar export and import (a round trip, hostile names, an empty store), and `AdminTests` the Admin report, move and sweep.
- `devops/local/docker/test-compose.py` runs the real images: backups land in the store and not on the host's disk, a folder from the earlier release is imported once, stopping the store answers `503` without breaking anything else and a store started again has lost nothing, and a hostile tar is refused without changing the store. The `files` and `storage` assertions are in `test_ops.py`.

Observed, not assumed: the contract ran against MinIO built from the pinned source in a disposable container. **Not run** against Amazon S3, Azure or any other provider.
