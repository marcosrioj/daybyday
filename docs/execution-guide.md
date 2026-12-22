# Working on DayByDay

Complete the reading order in [AGENTS.md](../AGENTS.md) before starting. Use a development checkout separate from any personal installation. Confirm the requested outcome, affected data, constraints, tests and rollback path. Read the nearest implementation when a guide leaves a detail open.

## Choose the workstream

Use every row that applies. Read the linked guides before editing that part of the system.

| Workstream                                         | Read first                                                                                                                                                                                             | Verify                                                                                                                                          |
| -------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------- |
| Behaviour or ownership                             | [Daily workflow](business/README.md), [architecture](architecture/README.md), [change playbook](behavior-change-playbook.md)                                                                           | Current behaviour, affected callers, compatibility and failure cases                                                                            |
| .NET API                                           | [Backend](backend/README.md), [patterns](backend/patterns.md), [OpenAPI](backend/openapi.json)                                                                                                         | Locked build, xUnit, HTTP, concurrency and cancellation                                                                                         |
| Solution layout, data model, migrations or tooling | [Migration tool](backend/tools/migration-tool.md), [recovery](operations/recovery.md), [local security](security/README.md)                                                                            | Project and namespace alignment, model drift in both contexts, generated SQL, deployment grants, fresh install, upgrade, repeat run and restore |
| Frontend                                           | [Frontend conventions](frontend/README.md), [visual review](frontend/visual.md), [API contracts](backend/README.md)                                                                                    | Lint, types, English locale, Vitest, build, Playwright and affected live flows                                                                  |
| Authentication or data protection                  | [Threat model](security/daybyday-threat-model.md), [security](security/README.md)                                                                                                                      | Rejection paths, origin isolation, secret handling and recovery                                                                                 |
| Docker, installation, backup or files              | [Operations](operations/README.md), [recovery](operations/recovery.md), [Admin](operations/admin.md), [object storage](backend/object-storage.md), [local verification](quality/local-verification.md) | Python tests, disposable native and Compose drills                                                                                              |
| Providers or MCP                                   | [Integration guides in the index](README.md), [MCP](integrations/mcp.md), [optional Cloudflare Tunnel](integrations/cloudflare-tunnel.md), [security](security/README.md)                              | Provider-specific synthetic tests, consent, scoped discovery and calls, concurrent key changes, route isolation and revocation                  |
| Documentation or review                            | [References](architecture/reference-map.md), [status](implementation-status.md), [verification](verification.md), [remaining work](future/README.md)                                                   | Commands, file and heading links, English, claims and limitations                                                                               |

## Documentation standard

- Keep the root README short. Use [AGENTS.md](../AGENTS.md) for startup instructions and [docs/README.md](README.md) for discovery. Put durable technical knowledge in the most specific guide under `docs/`. Link to the owning guide instead of duplicating a procedure.
- Use clear English, descriptive headings and relative links to files or stable headings. Write commands from the repository root and name any required working directory, tool version, role, environment variables and expected outcome.
- Explain ownership, user impact and limitations. For operational changes include prerequisites, a safe synthetic example, verification, failure handling, recovery and any irreversible step. Keep secrets, personal data and machine-specific account names out of examples and evidence.
- Record reusable decisions and source revisions in the architecture guides. Keep current behaviour in feature guides, completed checks in the verification record and unverified scenarios in remaining work. Refresh the index, cross-links, generated contracts, screenshots and checks in the same change when applicable.
- Run `python3 -B tests/docs.py` and review the rendered instructions. A valid link alone cannot prove that a command still works.

## Check documentation against behaviour

1. Trace the action from its entry points to the feature that owns it. Compare the current guide, visible labels, sample requests and responses, defaults, limits, permissions and stored data with the implementation. Check retries, cancellation, partial failures and recovery where relevant.
2. Verify any difference with the smallest safe local test, using synthetic data. Preserve working business rules and existing records. If the intended behaviour already works, correct the guide. When addressing a defect, keep the fix limited to the failing case and test the previously successful path too.
3. Find other descriptions of the same behaviour, including help text, CLI output, contracts, screenshots and security or recovery guidance. Update those and the [guide index](README.md) together. Keep historical verification entries tied to their original revision. Record new evidence separately.
4. Run the [documentation and contract checks](quality/local-verification.md#documentation-and-contracts) and affected feature suites. Inspect generated diffs before accepting them. Report the behaviour preserved, guides checked and anything still unverified. If a feature has no user-visible or contract changes, explain that finding without rewriting unrelated guides.

## Local checks

Run all checks on a local development machine. Use the SDK pinned by `global.json`, Node 24.15.0, Python 3.10+ and the checked-in locks. Install Ruff as described in the [formatting guide](quality/local-verification.md#formatting). The first restore needs network access.

```sh
git status -sb
dotnet tool restore
dotnet restore DayByDay.slnx --locked-mode
dotnet build DayByDay.slnx -c Release --no-restore
dotnet test DayByDay.slnx -c Release --no-build
./ef migrations-check Security
./ef migrations-check Knowledge
python3 -B tests/docs.py
python3 -B devops/local/docker/test_ops.py
python3 -B devops/local/docker/test_setup.py
DAY_EXPORT_SCHEMA="$PWD/docs/backend/openapi.json" dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build --filter FullyQualifiedName~OpenApiTests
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

Open [DayByDay.slnx](../DayByDay.slnx) in Rider or open the repository root in VS Code with C# Dev Kit. Use the exact SDK in [global.json](../global.json). The web entry point is [DayByDay.Api.Host](../dotnet/DayByDay.Api.Host/Program.cs). It hosts the API and MCP. Feature libraries run inside that process. [DayByDay.Tools.Integrations](../dotnet/DayByDay.Tools.Integrations/Program.cs) is a separate CLI.

```sh
dotnet restore DayByDay.slnx --locked-mode
dotnet build DayByDay.slnx -c Debug --no-restore
dotnet test DayByDay.slnx -c Debug --no-build
```

To debug a feature without a database, open the [Google Tasks tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/GoogleTask/GoogleTasksTests.cs) in VS Code or Rider. Set a breakpoint in the [task adapter](../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTasks.cs) and debug the corresponding test from Test Explorer. Requests use a synthetic HTTP handler.

### Trace a request in the host

On Linux use the prerequisites below, build **Debug**, then run `tests/native.sh --debug`.

1. Set a breakpoint in [LocalAccessMiddleware](../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs) or the [activity query](../dotnet/DayByDay.Security.Business.Session/Activity/Queries/GetActivity/GetActivityQueryHandler.cs).
2. Attach to the PID printed by the script. In VS Code with C# Dev Kit, search for **Attach to a .NET** in the command palette. In Rider use **Run → Attach to Process**.
3. Press Enter in the terminal to run the [HTTP client](../tests/http_checks.py). Step through a request. Continue execution before repeating.
4. Detach, then type `q` and press Enter to stop the temporary services. The [Vite demo](frontend/README.md#debug-the-frontend) runs independently.

## Disposable native integration

Use a non-root Linux account, the Release build, PostgreSQL 19 utilities (`initdb`, `pg_ctl`, `createdb`, `psql`, `pg_dump`, `pg_restore`), Python 3 and OpenSSL 3. The script also recognizes a local PostgreSQL distribution in `.tools/postgres`. Leave loopback port 17443 free. A private temporary socket directory isolates the database. Run `tests/native.sh` from the root. The [native fixture](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/NativeHttpsTests.cs) starts the host pipeline with a synthetic Google HTTP handler. The script exports the host's environment (a fixture owner address, a fixture Google client, a random `DAY_VAULT_KEY` and a fixture certificate as PEM text), so no private folder exists. It tests clean and repeat migration (including `PrivateState`), grants, HTTPS, sign-in, Google consent, logout, CSRF, MCP scopes, key management, linked activity, the read-only OpenAI status, the removed ChatGPT routes, backup recovery and disconnected Gmail routes. Run it via the script. The ordinary .NET suite skips that fixture outside its disposable database. It removes the temporary database on normal exit.

## Disposable Compose drill

Build the three local images (host, PostgreSQL and object store) with `./daybyday build`. The first build of the store compiles MinIO from source and needs the network. On a development machine with ports 17443 and 18081 free, run the following checks separately from the native script.

```sh
python3 -B devops/local/docker/test-compose.py
python3 -B devops/local/docker/test-compose.py --origin-port 8082
python3 -B devops/local/docker/test_restore.py
```

The two runs of `test-compose.py` use temporary loopback bindings for HTTPS and a [simulated connector and Google issuer](../devops/local/docker/test-connector.mjs). Docker may need to pull the pinned Node image. The test app runs on an internal network and trusts a temporary test certificate for the exchange. Neither run starts cloudflared or changes host trust. Both begin with browser tunnelling disabled, complete setup, disconnect Google and restart. Port 8081 then exercises separate browser and machine hostnames. Port 8082 exercises a shared hostname. Check the HTTP entry redirect, rejected insecure POSTs, sign-in on both origins, private routes, MCP and signed Gmail pushes after sign-out, and restored records. Each run also starts the disposable object store: backups must reach it and stay off the host disk, a backup folder from the earlier release must be imported once, a stopped store must answer 503 without loss, a hostile tar must be refused and the owner's Admin pages must report the store and apply a variable at once.

The restore script checks a database export, a store tar and an isolated restore of both with no web listener. These scripts use random project names and remove only their temporary volumes. See [local verification](quality/local-verification.md) for scanning. Never use personal data as a fixture.
