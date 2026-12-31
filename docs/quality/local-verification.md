# Local verification

Run builds, tests and scans on your own machine, from the repository root, with synthetic data. The [execution guide](../execution-guide.md#local-checks) lists the usual commands.

## Choose the checks

| Change                                   | Run                                                                                                                                                                                                                                       |
| ---------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Documentation                            | `python3 -B tests/docs.py`, `./format --check` and `git diff --check`                                                                                                                                                                     |
| .NET code                                | The full .NET suite and `./ef migrations-check` for each module                                                                                                                                                                           |
| Database, sign-in, MCP                   | The .NET suite and the [native drill](#drills)                                                                                                                                                                                            |
| Web app                                  | Lint, types, Vitest, build and Playwright in Chromium, Firefox and WebKit                                                                                                                                                                 |
| Docker, installer, backups or data files | `test_ops.py`, `test_setup.py` and the [native and Compose drills](#drills)                                                                                                                                                               |
| Messages                                 | The .NET suite, Playwright and the drills. The shared scenarios run over every channel with the simulator, a synthetic Gmail and two made-up mail services. They use signed synthetic requests, and none reaches Twilio, Google or OpenAI |
| Object store or its client               | The [object store contract](#object-store) against a real service                                                                                                                                                                         |
| Providers                                | The .NET suite. It uses synthetic answers. A check with a real account is separate and needs a disposable account                                                                                                                         |

The .NET suite starts a disposable PostgreSQL and connects with the [permissions](../../devops/local/docker/permissions.sql) of the installed app, so a write that an installation would refuse fails there too.

Record what ran and what did not in the [verification record](../verification.md).

## Documentation and contracts

Run the first two commands for every change. Include the .NET drift checks for affected API or MCP contracts and the web test for affected API or UI contracts.

```sh
python3 -B tests/docs.py
git diff --check
dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build --filter 'FullyQualifiedName~OpenApiTests|FullyQualifiedName~EachDocumentedScopeMatchesToolDiscovery'
npm --prefix apps/web test -- tests/openapi.test.ts
```

- The [offline checker](../../tests/docs.py) checks the index, links, headings and JSON examples.
- `OpenApiTests` compares the [contract](../backend/openapi.json) with the host, and the web test compares the generated types. For an intended change, [regenerate both](../frontend/README.md#update-the-api-contract).
- The MCP test compares the [permissions table](../integrations/mcp.md#permissions) with the tools that each scope opens. Keep one row for each scope.

## Drills

**Native.** `tests/native.sh` starts a disposable PostgreSQL and the Release host with a synthetic Google, then checks migrations, grants, sign-in, integrations, OAuth, MCP, the central memory, simulated messages, backups and refusals over HTTPS. It needs a regular Linux user, OpenSSL 3, Python 3, port 17443 and the PostgreSQL 19 tools on PATH or in `.tools/postgres`.

The native drill currently stops at the retired `GET /api/mail` in `tests/http_checks.py`. For the current email and SMS replay contract, run the Release integration tests with `--filter FullyQualifiedName~Reprocess`. These exercise the application over MCP with disposable accounts.

**Compose.** These run the real images in disposable projects with random names and remove only their own volumes. They need `./daybyday build` first and ports 17443 and 18081. A simulated connector stands in for Cloudflare, and synthetic requests with a valid signature stand in for Twilio.

```sh
python3 -B devops/local/docker/test-compose.py
python3 -B devops/local/docker/test-compose.py --origin-port 8082
python3 -B devops/local/docker/test_restore.py
```

Build images only when no installation on the same computer would pick them up by accident. A running installation keeps its images until `./setup.sh` or `./daybyday up`. To be safe beside one, run the drills from a copy of the checkout whose [compose.yml](../../devops/local/docker/compose.yml) names another tag than `:v3`, and remove those images afterwards.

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

The contract tests in `Tests/Storage` run on every build against the in-memory store. They run against a real S3-compatible service only when `ENV_TEST_S3_ENDPOINT`, `ENV_TEST_S3_ACCESS_KEY` and `ENV_TEST_S3_SECRET_KEY` are set, so a build never needs a network. To run them against the bundled store, build the image with `./daybyday build`, start a disposable container with synthetic keys and an empty data folder inside the checkout's git-ignored `outputs/` (Docker Desktop shares only some paths), run the tests and remove the container and folder:

```sh
mkdir -p outputs/s3t/data && chmod 700 outputs/s3t outputs/s3t/data
(umask 077; openssl rand -hex 10 > outputs/s3t/access-key; openssl rand -hex 20 > outputs/s3t/secret-key)
docker run -d --rm --name day-storage-test --read-only --cap-drop ALL --security-opt no-new-privileges \
  --tmpfs /tmp:size=64m --user "$(id -u):$(id -g)" -p 127.0.0.1:19000:9000 \
  -v "$PWD/outputs/s3t/data:/data" \
  -e MINIO_ROOT_USER="$(cat outputs/s3t/access-key)" \
  -e MINIO_ROOT_PASSWORD="$(cat outputs/s3t/secret-key)" daybyday-storage:v3
ENV_TEST_S3_ENDPOINT=http://127.0.0.1:19000 ENV_TEST_S3_ACCESS_KEY="$(cat outputs/s3t/access-key)" \
  ENV_TEST_S3_SECRET_KEY="$(cat outputs/s3t/secret-key)" \
  dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build \
  --filter FullyQualifiedName~Tests.Storage
docker rm -f day-storage-test && rm -rf outputs/s3t
```

## Large collections

[ScaleMeasurementTests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Scale/ScaleMeasurementTests.cs) stays skipped unless `ENV_MEASURE_SCALE=1`. It seeds one person with 100,000 questions with two tags each (one tag on a third of them), 200,000 activity entries and 20,000 tasks, encrypted as an installation keeps them, and runs `ANALYZE`. It times each query twice and reports the second run, and times a new encryption key once. `ENV_SCALE_QUESTIONS`, `ENV_SCALE_ACTIVITY` and `ENV_SCALE_TASKS` change the sizes. Use a private disposable PostgreSQL such as `.tools/postgres`.

```sh
ENV_MEASURE_SCALE=1 dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build \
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
  for image in daybyday-host:v3 daybyday-postgres:v3 daybyday-storage:v3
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
