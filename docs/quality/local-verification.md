# Local verification

Run builds, tests and scans on your development machine. Work from the repository root and use synthetic data. Keep personal credentials, logs and backups outside the checkout.

## Choose the checks

- For documentation changes, run `python3 -B tests/docs.py` and `git diff --check`.
- For application changes, follow the [local build and test commands](../execution-guide.md#local-checks). They cover .NET, both EF Core models, the web app, browser tests and Docker configuration.
- For database, security and integration changes, run the [native Linux drill](../execution-guide.md#disposable-native-integration) with a disposable database and HTTPS certificate.
- For deployment and recovery changes, run `python3 -B devops/local/docker/test_ops.py` and `python3 -B devops/local/docker/test_setup.py`. The launcher tests use simulated host tools. Run the [Compose drill](../execution-guide.md#disposable-compose-drill) for local production images, owner sign-in, the MCP listener, signed Gmail pushes and activity persistence. The drill uses a synthetic Google issuer and connector. The public tunnel stays disabled.
- For Gmail and OpenAI, run the [mail](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail) and [OpenAI](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/OpenAi) tests, the push and scope cases in `SessionMiddlewareTests`, `tests/native.sh` and the browser tests for [settings](../../apps/web/tests/mail-settings.spec.ts) and [notifications](../../apps/web/tests/notifications.spec.ts). They use fake providers, synthetic addresses and simulated browser permissions. Check [alerts on a device](../frontend/README.md#browser-notifications) separately. A live mail check needs a disposable Google account, Pub/Sub and an OpenAI Platform key with a budget. Record it separately in the [verification record](../verification.md).
- For Settings backups, run the [file and gate tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Backup), [disposable HTTP checks](../../tests/backup_checks.py) through `tests/native.sh`, both Compose configurations and the [browser tests](../frontend/visual.md). Use synthetic archives. Verify rejection before confirmation, transaction rollback on a failed insert with the settings unchanged, restoration of records and mail and OpenAI settings from a safety copy, preservation across restart and connector isolation. The [settings tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Backup/BackupSettingsTests.cs) check that restored settings never replace credentials.
- For attachments, backups and Admin, run the [storage](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Storage) and [Admin](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Session/AdminTests.cs) tests, `LegacyBackupImportTests`, the web `admin.spec.ts` scenarios and the Compose drill. Run the [object store contract](#object-store) against a real S3 service when the store, its image or the S3 client changes. Check Admin on a real phone and on Firefox and WebKit separately.
- For database networking changes, check that PostgreSQL publishes no port, that its Docker network is `internal`, that the application and migrator sign in as `dayapp` and `migrator` with SCRAM passwords and that `pg_hba.conf` rejects everything else. [test-compose.py](../../devops/local/docker/test-compose.py) asserts these on the real images.
- For a change to a host setting, check that the application container has no volume and no `DAY_CONFIG`, `DAY_GOOGLE_DIR`, `DAY_MCP_DIR` or `DAY_OPENAI_DIR` variable, and that every value reaches it as an environment variable ([test_ops.py](../../devops/local/docker/test_ops.py) and test-compose.py).
- To verify macOS support, run the applicable local checks on a Mac and record the hardware and software versions.

Record completed checks and any gaps in the [verification record](../verification.md). Keep results from simulated clients separate from live provider checks.

## Documentation and contracts

Follow the [documentation sync check](../execution-guide.md#check-documentation-against-behaviour) for each change. Run these commands from the repository root with the [local prerequisites](../execution-guide.md#local-checks). The focused tests require a current Release build and the web dependencies. They use local files and a disposable MCP host.

```sh
python3 -B tests/docs.py
git diff --check
dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build --filter 'FullyQualifiedName~OpenApiTests|FullyQualifiedName~EachDocumentedScopeMatchesToolDiscovery'
npm --prefix apps/web test -- tests/openapi.test.ts
```

- The [offline checker](../../tests/docs.py) checks the reading path, index, relative links, headings and JSON examples. Read the affected instructions and run safe examples against disposable data. Parsing a sample alone does not validate its meaning.
- With `DAY_EXPORT_SCHEMA` unset, [OpenApiTests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/OpenApiTests.cs) compares the generated document with [OpenAPI](../backend/openapi.json). The [client test](../../apps/web/tests/openapi.test.ts) generates types in memory and compares them to the saved TypeScript. For an intentional change, [regenerate both files](../frontend/README.md#update-the-api-contract), review the diff and repeat the checks without the export variable.
- The [MCP transport test](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mcp/McpTransportTests.cs) issues a synthetic key per scope and compares discovery to the [permissions table](../integrations/mcp.md#permission-scopes). Keep one row per scope with comma-separated tool names in the second column. Test authorization and denial independently.
- For changes to navigation, labels, errors or help text, run the affected [browser scenarios](../frontend/visual.md) and compare their screenshots with the user guide. For changes to retention, consent or restore, check the [security model](../security/README.md) and [recovery instructions](../operations/recovery.md).

## Local outputs

Keep generated reports, workbooks and other local handoffs in `outputs/`. [Git](../../.gitignore) and [Prettier](../../.prettierignore) ignore these directories. Before committing, run `git diff --cached --name-only` to review the staged files. Run `git ls-files -- ':(glob)**/outputs/**'` to check the index. It should print nothing. Keep maintained guides, synthetic screenshots and API contracts in their documented project locations.

## Formatting

The [format script](../../format) runs the same tools from any working directory. For development, install Ruff 0.14.10 on PATH or put the standalone executable at `.tools/ruff` in the checkout. The script prefers that local copy. With an active Python development environment, prepare the tools from the repository root.

```sh
python3 -m pip install ruff==0.14.10
npm --prefix apps/web ci --strict-peer-deps
dotnet tool restore
dotnet restore DayByDay.slnx --locked-mode
./format --check
```

Run `./format` to apply fixes, inspect the diff and run `./format --check` again. These tools are development dependencies. The installer does not use them.

- Prettier covers supported files across the repository, including Markdown, JSON, YAML, HTML, CSS, JavaScript and TypeScript. The [ignore list](../../.prettierignore) protects tool state, dependency locks and the generated OpenAPI document. The web package formats its TypeScript client as part of `npm run api:generate`.
- [Ruff](../../ruff.toml) sorts imports and formats Python at 100 columns. Check mode also reports lint errors.
- The SDK formatter applies [C# conventions](../../.editorconfig). CSharpier formats C# and project XML, including the solution and shared props. Both commands exclude EF Core migration directories to preserve released migrations and generated snapshots.

## Object store

The contract tests in `Tests/Storage` run on every build against the in-memory store. They run against a real S3-compatible service only when `DAY_TEST_S3_ENDPOINT`, `DAY_TEST_S3_ACCESS_KEY` and `DAY_TEST_S3_SECRET_KEY` are set, so a build never needs a network. To run them against the bundled store, build the image with `./daybyday build`, start a disposable container with synthetic keys and an empty data folder inside the checkout's git-ignored `outputs/` (Docker Desktop shares only some paths), run the tests and remove the container and folder:

```sh
mkdir -p outputs/s3t/data && chmod 700 outputs/s3t outputs/s3t/data
(umask 077; openssl rand -hex 10 > outputs/s3t/access-key; openssl rand -hex 20 > outputs/s3t/secret-key)
docker run -d --rm --name day-storage-test --read-only --cap-drop ALL --security-opt no-new-privileges \
  --tmpfs /tmp:size=64m --user "$(id -u):$(id -g)" -p 127.0.0.1:19000:9000 \
  -v "$PWD/outputs/s3t/data:/data" \
  -e MINIO_ROOT_USER="$(cat outputs/s3t/access-key)" \
  -e MINIO_ROOT_PASSWORD="$(cat outputs/s3t/secret-key)" daybyday-storage:minio
DAY_TEST_S3_ENDPOINT=http://127.0.0.1:19000 DAY_TEST_S3_ACCESS_KEY="$(cat outputs/s3t/access-key)" \
  DAY_TEST_S3_SECRET_KEY="$(cat outputs/s3t/secret-key)" \
  dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build \
  --filter FullyQualifiedName~Tests.Storage
docker rm -f day-storage-test && rm -rf outputs/s3t
```

The Compose drill (`python3 -B devops/local/docker/test-compose.py`, also with `--origin-port 8082`) starts the real images with a disposable store and checks that backups reach it, that a folder from the earlier release is imported once, that a stopped store answers 503 and loses nothing, that a hostile tar is refused, that Admin reads the store and that the owner's address and another user's address answer their own challenge and metadata, with the static key refused at the other user's address. Stop only containers you started.

## Large collections

[ScaleMeasurementTests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Scale/ScaleMeasurementTests.cs) stays skipped unless `DAY_MEASURE_SCALE=1`. It seeds 100,000 questions with two tags each (one tag on a third of them), 200,000 activity entries and 20,000 tasks, runs `ANALYZE` and times each query twice, reporting the second run. `DAY_SCALE_QUESTIONS`, `DAY_SCALE_ACTIVITY` and `DAY_SCALE_TASKS` change the sizes. Use a private disposable PostgreSQL such as `.tools/postgres`.

```sh
DAY_MEASURE_SCALE=1 dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build \
  --filter FullyQualifiedName~ScaleMeasurementTests --logger "console;verbosity=detailed"
```

The browser side is [scale.spec.ts](../../apps/web/tests/scale.spec.ts) with the same variable. Results belong in the [verification record](../verification.md).

## Local security checks

Run `(cd apps/web && npm audit --audit-level=high)` to check frontend dependencies. The locked .NET restore also runs NuGet auditing. Package audits and initial tool or vulnerability database downloads require network access.

With Trivy installed, run the following from the repository root. The secret scan writes its report to a private temporary directory. Keep the report private and review the exit status before scanning images.

```sh
report_dir=$(mktemp -d) &&
trivy fs --scanners secret --exit-code 1 --format json --output "$report_dir/findings.json" \
  --skip-dirs apps/web/node_modules --skip-dirs apps/web/dist \
  --skip-dirs apps/web/test-results --skip-dirs .tools \
  --skip-dirs '**/bin' --skip-dirs '**/obj' .
```

Build the local images before scanning them. A failed download or an unavailable scanner leaves the check incomplete.

```sh
(
  set -e
  ./daybyday build
  for image in daybyday-host:google daybyday-postgres:google daybyday-storage:minio
  do
    trivy image --image-src docker --scanners vuln --severity HIGH,CRITICAL --exit-code 1 "$image"
  done
)
```

## Linux tool checksums

These SHA-256 digests identify the archives used for the Linux checks. Use `sha256sum` to verify the matching download before extracting it.

| Archive                                                                                                                         | SHA-256                                                            |
| ------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------ |
| [PostgreSQL 19.0 source](https://ftp.postgresql.org/pub/source/v19.0/postgresql-19.0.tar.bz2)                                   | `a89fd70efbad6a08c7dbed8d4872e3af30170d9e5ca9dc7906523be95b4e692d` |
| [Trivy 0.77.0 for Linux amd64](https://github.com/aquasecurity/trivy/releases/download/v0.77.0/trivy_0.77.0_Linux-64bit.tar.gz) | `c9504e6ff8184b91e8e7266c84ad8538f76347f1e5488e07cb083855883cd9a6` |
