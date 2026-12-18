# Working on DayByDay

Complete the reading order in [AGENTS.md](../AGENTS.md) before starting. Use a development checkout separate from any personal installation. Confirm the requested outcome, affected data, constraints, tests and rollback path. Read the nearest implementation when a guide leaves a detail open.

## Choose the workstream

Use every row that applies. Read the linked guides before editing that part of the system.

| Workstream                                         | Read first                                                                                                                                                                | Verify                                                                                                                                              |
| -------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| Behaviour or ownership                             | [Daily workflow](business/README.md), [architecture](architecture/README.md), [change playbook](behavior-change-playbook.md)                                              | Current behaviour, affected callers, compatibility and failure cases                                                                                |
| .NET API or background work                        | [Backend](backend/README.md), [patterns](backend/patterns.md), [OpenAPI](backend/openapi.json)                                                                            | Locked build, xUnit, HTTP, concurrency and cancellation                                                                                             |
| Solution layout, data model, migrations or tooling | [Migration tool](backend/tools/migration-tool.md), [recovery](operations/recovery.md), [keys](security/README.md)                                                         | Project and namespace alignment, model drift in all four contexts, generated SQL, deployment grants, fresh install, upgrade, repeat run and restore |
| Frontend                                           | [Frontend conventions](frontend/README.md), [visual review](frontend/visual.md), [API contracts](backend/README.md)                                                       | Lint, types, English locale, Vitest, build, Playwright and affected live flows                                                                      |
| Authentication or data protection                  | [Threat model](security/daybyday-threat-model.md), [security](security/README.md), [WebAuthn](security/webauthn.md)                                                       | Rejection paths, session isolation, secret handling and recovery                                                                                    |
| Docker, installation or backup                     | [Operations](operations/README.md), [recovery](operations/recovery.md), [local verification](quality/local-verification.md)                                               | Python tests, disposable native and Compose drills                                                                                                  |
| Providers or MCP                                   | [Integration guides in the index](README.md), [MCP](integrations/mcp.md), [optional Cloudflare Tunnel](integrations/cloudflare-tunnel.md), [security](security/README.md) | Provider-specific synthetic tests, consent, scoped discovery and calls, concurrent key changes, route isolation, vault locking and revocation       |
| Documentation or review                            | [References](architecture/reference-map.md), [status](implementation-status.md), [verification](verification.md), [remaining work](future/README.md)                      | Commands, file and heading links, English, claims and limitations                                                                                   |

## Documentation standard

- Keep the root README short. Use [AGENTS.md](../AGENTS.md) for startup instructions and [docs/README.md](README.md) for discovery. Put durable technical knowledge in the most specific guide under `docs/`. Link to the owning guide instead of duplicating a procedure.
- Use clear English, descriptive headings and relative links to files or stable headings. Write commands from the repository root and name any required working directory, tool version, role, environment variables and expected outcome.
- Explain ownership, user impact and limitations. For operational changes include prerequisites, a safe synthetic example, verification, failure handling, recovery and any irreversible step. Keep secrets, personal data and machine-specific account names out of examples and evidence.
- Record reusable decisions and source revisions in the architecture guides. Keep current behaviour in feature guides, completed checks in the verification record and unverified scenarios in remaining work. Refresh the index, cross-links, generated contracts, screenshots and checks in the same change when applicable.
- Run `python3 -B tests/docs.py` and review the rendered instructions. A valid link alone cannot prove that a command still works.

## Local checks

Run all checks on a local development machine. Use the SDK pinned by `global.json`, Node 24.15.0, Python 3.10+ with [`cryptography`](operations/README.md#host-packages-and-docker-access) and the checked-in locks. Install Ruff as described in the [formatting guide](quality/local-verification.md#formatting). The first restore needs network access.

```sh
git status -sb
dotnet tool restore
dotnet restore DayByDay.slnx --locked-mode
dotnet build DayByDay.slnx -c Release --no-restore
dotnet test DayByDay.slnx -c Release --no-build
./ef migrations-check Planning
./ef migrations-check Security
./ef migrations-check Automation
./ef migrations-check Operations
python3 -B tests/docs.py
python3 -B devops/local/docker/test_ops.py
python3 -B devops/local/docker/test_setup.py
cd apps/web
npm ci --strict-peer-deps
npm run api:generate
npm run lint
npm run locales:check
npm run typecheck
npm test
npm run build
npx --no-install playwright install chromium firefox webkit
npm run e2e
cd ../..
./format --check
git diff --check
```

## Debug the .NET projects

Open [DayByDay.slnx](../DayByDay.slnx) in Rider or open the repository root in VS Code with C# Dev Kit. Use the exact SDK in [global.json](../global.json). The web entry point is [DayByDay.Api.Host](../dotnet/DayByDay.Api.Host/Program.cs). It hosts the API, SignalR, scheduler, Watchdog and MCP. Feature libraries run inside that process. [DayByDay.Tools.Integrations](../dotnet/DayByDay.Tools.Integrations/Program.cs) is a separate CLI.

```sh
dotnet restore DayByDay.slnx --locked-mode
dotnet build DayByDay.slnx -c Debug --no-restore
dotnet test DayByDay.slnx -c Debug --no-build
```

To debug without a database, set a breakpoint inside `TaskRules.Next` in [TaskRules.cs](../dotnet/DayByDay.Planning.Common.Domain/BusinessRules/TaskItem/TaskRules.cs). Debug `UntimedRecurringTasksDoNotAcquireMidnight` in [TaskRulesTests.cs](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/TaskItem/TaskRulesTests.cs) from the editor's test runner.

### Trace a request in the host

On Linux, run as a non-root user with PostgreSQL 19 (`initdb`, `pg_ctl`, `createdb`, `psql`), OpenSSL 3, Python 3 and curl on PATH. Debug mode also accepts a local PostgreSQL distribution with `bin`, `lib` and `share` in `.tools/postgres`. It uses free loopback ports 17443 for HTTPS and 55439 for a disposable SCRAM cluster. It does not need Docker or use an installed vault. The script enables the legacy local task handler only for its disposable database. The installed web app uses the [Google Tasks adapter](../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTasks.cs). Test that adapter without personal credentials using the [Google tests](integrations/google-calendar.md#verify-without-a-google-account).

```sh
tests/native.sh --debug
```

1. Set a breakpoint on `var request = command.Request` in [TaskItemsCreateTaskItemCommandHandler.cs](../dotnet/DayByDay.Planning.Business.TaskItem/Commands/CreateTaskItem/TaskItemsCreateTaskItemCommandHandler.cs).
2. Attach to the **PID printed by the script**. In [VS Code](https://code.visualstudio.com/docs/csharp/debugging), use the command palette and search for **Attach to a .NET**. In [Rider](https://www.jetbrains.com/help/rider/attach-to-process.html), select **Run → Attach to Process**.
3. Press Enter in the terminal. The [test client](../tests/http_checks.py) creates a temporary vault on first use, submits a task and reads it back. Continue in the debugger. Press Enter for another task. The client allows up to ten minutes per request.
4. Detach or resume the debugger before typing `q` and pressing Enter. Normal exit stops both processes and removes the temporary credentials, certificate and database. If startup fails, check the required binaries and ports. Keep the personal installation running.

This is an API exercise. The test client connects to the temporary TLS listener with its own CA and preserves the application's canonical HTTPS authority. The connector stays disabled. The [Vite demo](frontend/README.md#debug-the-frontend) runs independently. Running the host directly requires its own database roles, migrations, grants, TLS and machine files.

## Disposable native integration

On Linux, use a non-root account. Put PostgreSQL 19.0 tools (initdb, pg_ctl, psql, createdb, pg_dump and pg_restore), age and age-keygen 1.4.0, OpenSSL 3, curl, Python 3 and NSS certutil on PATH. See the [local tool checksums](quality/local-verification.md#linux-tool-checksums). Use free ports 7443, 8081, 8082 and 55439. Stop only known test instances.

```sh
ASPNETCORE_WEBROOT="$PWD/apps/web/dist" DAY_BROWSER_TEST="$PWD/apps/web/live.sh" tests/native.sh
```

The script creates temporary credentials, a SCRAM cluster, a test CA and separate databases for upgrades and recovery. The [HTTP checks](../tests/http_checks.py) simulate the connector on `127.0.0.1:8081` with a synthetic hostname and forwarded headers. They make no public tunnel connection. Allow at least one minute boundary for the scheduler test. The script never reads the owner's credentials. An interruption can leave a private temporary folder. Check which process and path the script created before cleaning up.

Run `tests/native.sh` without the two variables for REST, MCP, migration and recovery checks without browsers. To update the contract, run `DAY_EXPORT_SCHEMA="$PWD/docs/backend/openapi.json" tests/native.sh`, then `npm run api:generate` in `apps/web`. Review both generated files.

## Disposable Compose drill

With [host prerequisites](operations/README.md#prepare-the-machine) installed, Docker running and loopback ports 7443, 5432 and 15432 free, run `python3 -B devops/local/docker/test-compose.py` on a test machine. The script drives the production installer in a private terminal, checks the runtime, exercises repeat launches and removes its own random project and temporary volume. See [local verification](quality/local-verification.md) for additional checks and scanning. Never publish artifacts containing private data, production diagnostics or keys.

For tunnel changes, run the [CLI and Compose configuration tests](../devops/local/docker/test_ops.py) and the native checks. Verify that only the exact MCP POST succeeds with a valid key. Exercise the disabled configuration, rejected routes, host and protocol checks, lock and revocation. Keep real Cloudflare tokens and public routes out of automated tests. Record connector readiness, local tests and any separately authorized public check as distinct results.
