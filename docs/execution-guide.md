# Working on DayByDay

Complete the reading order in [AGENTS.md](../AGENTS.md) first. Use a checkout separate from any personal installation, and synthetic data only.

## Choose the guides

| Change                            | Read first                                                                                                                                                                                                                 | Verify                                                                                                                                                                                |
| --------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Behaviour                         | [Daily use](business/README.md), [architecture](architecture/README.md)                                                                                                                                                    | Current behaviour, callers and failure cases                                                                                                                                          |
| .NET API                          | [Backend](backend/README.md), [conventions](backend/patterns.md)                                                                                                                                                           | xUnit, HTTP contract, concurrency and cancellation                                                                                                                                    |
| Data model, migrations, layout    | [Migrations](backend/tools/migration-tool.md), [recovery](operations/recovery.md)                                                                                                                                          | Model drift, generated SQL, grants, fresh install and restore                                                                                                                         |
| Web app                           | [Web app](frontend/README.md), [backend](backend/README.md)                                                                                                                                                                | Lint, types, Vitest, build and Playwright                                                                                                                                             |
| Sign-in, roles or data protection | [Security](security/README.md), [encryption](security/encryption.md), [privacy](security/privacy.md)                                                                                                                       | Refusals, isolation between users, secrets                                                                                                                                            |
| Integrations or MCP               | [Integrations](integrations/README.md), [MCP](integrations/mcp.md)                                                                                                                                                         | Synthetic providers, consent, scopes, conflicts                                                                                                                                       |
| Messages                          | [Messages](integrations/messages.md), then [email](integrations/email.md) or [text messages](integrations/sms.md) with [running them](operations/sms.md), [OpenAI](integrations/openai.md), [privacy](security/privacy.md) | The shared scenarios over every channel and provider, signed synthetic requests, a synthetic OpenAI, consent, opt-outs and what an answer can do. Never a real send or a real mailbox |
| Docker, installer, backups, files | [Setup](setup.md), [commands](operations/README.md), [recovery](operations/recovery.md), [storage](backend/object-storage.md)                                                                                              | Python tests, native and Compose drills                                                                                                                                               |

## Make a change

1. Describe the current and the wanted behaviour with a synthetic example, and what must stay the same.
2. Find the module that owns the data. Check existing fields and actions before adding a concept.
3. Think through concurrent edits, retries, cancellation, a lost answer from a provider and a restore from an older backup.
4. Ask whether it works the same for every user, for a second provider and with a second server. If not, keep the difference behind the interface that owns it.
5. Put the behaviour in a [command or query handler](backend/patterns.md#where-logic-lives). Change the rules and their tests first, then the handler, HTTP, MCP and the web app. Export the contracts when they change.
6. Test the normal path, the refusals and the isolation between two users.
7. Update the owning guide and the [index](README.md), then run the checks below.

## Documentation standard

- Keep one guide for each subject, short and about the present. History belongs in Git. Link to the owning guide instead of repeating it.
- Use clear English, descriptive headings and relative links. Write commands from the repository root with the expected result.
- Keep secrets, personal data and machine names out of examples.
- Put completed checks in the [verification record](verification.md) and open ones in the [remaining work](future/README.md).

## Check documentation against behaviour

1. Trace the action from its entry points to the feature that owns it. Compare the guide with labels, requests, defaults, limits, permissions and stored data.
2. Verify a difference with the smallest safe local test. If the behaviour is right, correct the guide. If it is a defect, add a regression test and fix it.
3. Find other descriptions of the same behaviour: help text, CLI output, tool descriptions, the privacy statement and contracts.
4. Run the [documentation and contract checks](quality/local-verification.md#documentation-and-contracts) and report what stays unverified.

## Local checks

Use the SDK in `global.json`, Node 24.15.0, Python 3.10+ and the checked-in locks. The first restore needs the network.

```sh
dotnet tool restore
dotnet restore DayByDay.slnx --locked-mode
dotnet build DayByDay.slnx -c Release --no-restore
dotnet test DayByDay.slnx -c Release --no-build
./ef migrations-check Security
./ef migrations-check Memory
./ef migrations-check Planning
./ef migrations-check Messages
python3 -B devops/local/docker/test_ops.py
python3 -B devops/local/docker/test_setup.py
tests/native.sh
(cd apps/web && npm ci --strict-peer-deps && npm run lint && npm run locales:check && npm run typecheck && npm test && npm run build && npm run e2e)
python3 -B tests/docs.py
./format --check
git diff --check
```

[Local verification](quality/local-verification.md) explains the drills, the browsers and the scans.

## Debug

- **Web app.** `npm --prefix apps/web run dev` opens a demo with sample data on port 5173. It needs no backend.
- **Backend.** Open [DayByDay.slnx](../DayByDay.slnx) in Rider or VS Code with C# Dev Kit and debug a test. Provider calls use synthetic HTTP handlers.
- **Whole host.** On Linux, build **Debug** and run `tests/native.sh --debug`. Attach to the process ID it prints, then press Enter to send the [HTTP checks](../tests/http_checks.py).
