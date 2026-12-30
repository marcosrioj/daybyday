# Object storage

Attachments, backups and the files of an email that waits to be sent live in an S3-compatible object store, never on the application's disk. Features use [IObjectStore](../../dotnet/DayByDay.Common.Infrastructure.Storage/Abstractions/IObjectStore.cs) and know no provider.

| Area          | Key                                                                |
| ------------- | ------------------------------------------------------------------ |
| `attachments` | `attachments/<user>/<attachment>`                                  |
| `backups`     | `backups/<user>/<archive>/backup.daybyday.json` and `summary.json` |
| `messages`    | `messages/<user>/…`, one object for all files of one email         |

- The server builds every key from the current user. A key that does not match the pattern is refused before it reaches the store.
- An attachment is written before its row, and a deleted object is removed after the row. A crash leaves at most an unused file, which **Admin → Storage → Remove unused files** deletes.
- A backup is listed only once its `summary.json` exists. Attachment reads check a SHA-256.
- `backup.daybyday.json` is [encrypted](../security/encryption.md) with a key of its own and opens only under the name it was saved with. Its `summary.json`, which holds counts, and attachments are plain.
- The files of a draft or of an [email that waits](../integrations/email.md#attach-files) are one object, sealed with a key that is saved encrypted in the row of that email. The object goes when the email was sent or the draft is deleted. **Remove unused files** takes one without a row once it is an hour old, because an email that is being written may not have its row yet.
- When the store does not answer, attachments and backups return `storage_unavailable` (503), an email with files waits, and everything else works.
- An attachment holds up to 10 MiB and a backup up to 32 MiB. There is no limit on the total size.

## The bundled store

Compose runs MinIO as the `storage` service, built from its last upstream release by [Storage.Dockerfile](../../devops/local/docker/Storage.Dockerfile). It has no published port and no route out. Objects are in `ENV_HOME/storage`, and its keys are created in `ENV_HOME/app`. Upstream no longer publishes fixes, so plan to move to a maintained service.

## Use another S3 service

| Variable                                           | Default     | Meaning                                                  |
| -------------------------------------------------- | ----------- | -------------------------------------------------------- |
| `ENV_STORAGE_ENDPOINT`                             | none        | Address of the service. Leave it empty for Amazon S3.    |
| `ENV_STORAGE_BUCKET`                               | `daybyday`  | The bucket. It is created on first use.                  |
| `ENV_STORAGE_REGION`                               | `us-east-1` | Signing region.                                          |
| `ENV_STORAGE_ACCESS_KEY`, `ENV_STORAGE_SECRET_KEY` | none        | Credentials.                                             |
| `ENV_STORAGE_PATH_STYLE`                           | on          | `0` for virtual-hosted addresses, which Amazon S3 wants. |

1. Run `./daybyday backup`. It writes a tar of every object.
2. Change the values in the `x-store` block of [compose.yml](../../devops/local/docker/compose.yml), and give the `app` and `files` services a network that reaches the new service.
3. Import the tar with the `files` service (`--import-store`, reading from standard input). Unexpected names are refused.
4. Restart and compare the counts under **Admin → Storage**.

A service without the S3 API, such as Azure Blob Storage, needs one more class that implements `IObjectStore`. The [contract tests](../quality/local-verification.md#object-store) run against any S3 service. Only the bundled one was checked.
