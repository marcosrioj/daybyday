# Implementation status

Work began on December 17, 2026 from a clean `main` at `429ce62`. The test setup used one local owner and a fresh installation, with no personal data or live test accounts.

1. Review references and risks. Pin tools and establish the solution, installation, migrations and local checks.
2. Use a synthetic sentinel to test creation, locking, capture, restart, reading and isolated recovery.
3. Connect tasks, the calendar, history, routines, approval, cancellation and change notifications.
4. Keep provider access behind explicit consent. Test provider contracts and exercise MCP over HTTP.
5. Reinstall from lockfiles, review accessibility, threats and documentation, then record the results by environment.

Check the [verification record](verification.md) for actual activation and test coverage. A contract or screen alone cannot confirm that an integration is active.

## State after the drills

| Stage | Local result                                                                                                                                                                                                      | Follow-up                                                                                                     |
| ----- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------- |
| 1     | [References](architecture/reference-map.md), [threat model](security/daybyday-threat-model.md), solution and Compose in place                                                                                     | Run the relevant [local checks](quality/local-verification.md) before publishing changes.                     |
| 2     | Native PostgreSQL 19 and TLS on Linux. Verified backup, rotation with rollback and a recovered session in a new database. Docker Desktop for Linux verified rotation and recovery with a relocated encrypted kit. | Repeat on a Mac and a physical USB drive.                                                                     |
| 3     | Verified the daily planning workflow, calendar and notes, three templates, persistent execution, proposals and approval.                                                                                          | Extend rules and scheduling according to the [backlog](future/README.md).                                     |
| 4     | CLI adapters with synthetic contracts, [scoped MCP access](integrations/mcp.md) and optional [Cloudflare Tunnel configuration](integrations/cloudflare-tunnel.md). No external provider or public route enabled.  | Check client compatibility, account linking from the web interface and consent with authorized test accounts. |
| 5     | Build, local tests, visual validation and [evidence matrix](verification.md).                                                                                                                                     | Validate the Compose workflow on a test workstation before entering personal content.                         |

## English interface and content

The [web interface](frontend/README.md#workspace-and-themes) uses Canadian English and remembers the time zone and appearance. The default follows the system theme. A compact menu keeps search, notifications and locking available on smaller screens. New routine templates, generated summaries, prompts and CLI examples are in English. An upgrade preserves user content, saved routine names and historical summaries in their original language. The CLI now requires `RENEW` for TLS renewal and `YES` for the OneDrive and ChatGPT confirmations that request it.

## Backend compatibility

The [solution](../DayByDay.slnx) groups projects by module and responsibility. Project directories, project filenames, assembly names and namespaces follow the [solution folder order](backend/patterns.md#find-the-owning-project). Update external build paths to use `DayByDay.Api.Host` for the app and `DayByDay.Tools.Integrations` for provider commands.

Keep the frontend and host on the same revision and [regenerate API clients](frontend/README.md#update-the-api-contract). A successful `POST /api/session/setup` now returns the initial counts-only MCP key as a JSON string. Existing owners retain their current grant or revocation. The web interface manages a single scoped key through `GET` and `POST /api/mcp-access`. [MCP clients](integrations/mcp.md) connect to `POST /api/mcp` while the vault is unlocked. The earlier migration from the original single-purpose credential revokes that legacy key. Configure any new key under **Settings → MCP access**.

All .NET database operations use EF Core. Planning, Security, Automation and Operations each own a context, migrations, a snapshot and an `ef_migrations` history table. The original version 1 schema remains an [upgrade test fixture](../tests/fixtures/legacy/001.sql). The [migration tool](backend/tools/migration-tool.md) adopts version 1 installations and advances all four schemas in one transaction. All four backup compatibility markers remain at version 1.

After a verified backup and a new build, use `./ef database-update` to invoke `./daybyday migrate` with the app and backup worker stopped. Normal startup through `./daybyday up` also runs migrations and applies deployment permissions. For rollback, follow the [upgrade instructions](operations/README.md#upgrade-the-application).

## Reproduce the development checks

The paths below are examples for a temporary environment separate from the installation. Use a Linux development shell at the project root. Verify the SDK and adjust `PATH` for your machine.

```sh
export PATH="/tmp/dd-sdk:/tmp/dd-pg19/bin:/tmp/dayops/age:$PATH"
export DOTNET_ROOT=/tmp/dd-sdk DOTNET_CLI_HOME=/tmp/dd-home NUGET_PACKAGES=/tmp/dd-nuget
dotnet tool restore
dotnet restore --locked-mode -m:1
dotnet build -c Release --no-restore -m:1 -p:UseSharedCompilation=false --disable-build-servers
dotnet test -c Release --no-build -m:1
./ef migrations-check Planning
./ef migrations-check Security
./ef migrations-check Automation
./ef migrations-check Operations
python3 -B devops/local/docker/test_ops.py
python3 tests/docs.py
(cd apps/web && npm ci --strict-peer-deps && npm run lint && npm run typecheck && npm run locales:check && npm test && npm run build)
./format --check
```

The browser drill used temporary NSS and Playwright dependencies. The [execution guide](execution-guide.md) covers a clean development machine.

```sh
export PATH="/tmp/day-web-libs/usr/bin:$PATH"
export LD_LIBRARY_PATH="/tmp/day-web-libs/usr/lib/x86_64-linux-gnu:${LD_LIBRARY_PATH:-}"
export PLAYWRIGHT_BROWSERS_PATH=/tmp/day-web-browsers
(cd apps/web && npm run e2e)
ASPNETCORE_WEBROOT="$PWD/apps/web/dist" DAY_BROWSER_TEST="$PWD/apps/web/live.sh" tests/native.sh
```

To repeat the local kit recovery drill, follow the [disposable Compose instructions](execution-guide.md#disposable-compose-drill). The test creates a disposable installation. Never repeat a provider action to confirm a previous outcome. At the time of the initial handoff, no uploads or personal migrations were in progress and no push had been made.
