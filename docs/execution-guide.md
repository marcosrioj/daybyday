# Working on DayByDay

[Choose the scope](../AGENTS.md#choose-the-scope-first) before opening guides. For development, use a checkout separate from any personal installation and synthetic data only.

## Choose the guides

Combine the rows that apply. Read only the relevant sections and add rows as you discover dependencies. Even a small fix requires [all checks for the affected areas](quality/local-verification.md#choose-the-checks).

| Change                            | Where to start                                                                                                                              | What to check                                                                             |
| --------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------- |
| Documentation only                | The owning guide and the [documentation standard](#documentation-standard)                                                                  | Accuracy, index, links and formatting                                                     |
| Localized fix                     | Failing path, nearest tests and conventions for that area                                                                                   | Reproduce the defect with a regression test before fixing it                              |
| Business behaviour                | [Change steps](#change-application-behaviour), [daily use](business/README.md) and [ownership](architecture/README.md#who-owns-what)        | Callers, existing behaviour and failures                                                  |
| Architecture                      | [Architecture](architecture/README.md) and every affected area                                                                              | Ownership, dependencies, process state and compatibility                                  |
| Backend                           | [Conventions](backend/patterns.md), [ownership](architecture/README.md#who-owns-what) and affected [HTTP routes](backend/README.md)         | Architecture tests, contracts, concurrency and cancellation                               |
| Web app                           | [Frontend](frontend/README.md), affected [API contracts](frontend/README.md#update-the-api-contract) and [routes](backend/README.md#routes) | UI behaviour and agreement with the host                                                  |
| Solution layout or tooling        | [Projects](backend/patterns.md#projects) and the [EF tool](backend/tools/migration-tool.md#use-the-ef-tool)                                 | Names, dependencies and locks. For layout changes, also apply the persistence row         |
| Persistence and migrations        | [Persistence](backend/README.md#persistence), [migrations](backend/tools/migration-tool.md) and [recovery](operations/recovery.md)          | Model drift, generated SQL, explicit grants, fresh install and restore from older backups |
| Sign-in, roles or data protection | [Security](security/README.md), [encryption](security/encryption.md) and [privacy](security/privacy.md)                                     | Refusals, isolation between users and secrets                                             |
| Integrations or MCP               | [Integrations](integrations/README.md) and affected [MCP tools](integrations/mcp.md)                                                        | Synthetic providers, consent, scopes and conflicts                                        |
| Messages                          | [Messages](integrations/messages.md), [OpenAI](integrations/openai.md) and [privacy](security/privacy.md)                                   | Replies, consent and opt-outs across all channels and providers                           |
| Email or SMS                      | The Messages row plus [email](integrations/email.md) or both [texts](integrations/sms.md) and [SMS operations](operations/sms.md)           | Synthetic mailboxes and signed test requests                                              |
| Docker, installer or settings     | [Setup](setup.md), [commands](operations/README.md) and affected [variables](operations/admin.md#variables)                                 | Installation, updates and configuration                                                   |
| Backups or data files             | [Recovery](operations/recovery.md), [storage](backend/object-storage.md) and affected [commands](operations/README.md)                      | Restore compatibility and the object store contract                                       |

For message tests, simulate OpenAI and all providers. Never send a real message or use a real mailbox.

## Change application behaviour

1. Describe the current and the wanted behaviour with a synthetic example, and what must stay the same.
2. Find the module that owns the data. Check existing fields and actions before adding a concept.
3. Think through concurrent edits, retries, cancellation, a lost answer from a provider and a restore from an older backup.
4. Ask whether it works the same for every user, for a second provider and with a second server. If not, keep the difference behind the interface that owns it.
5. Put the behaviour in a [command or query handler](backend/patterns.md#where-logic-lives). Change the rules and their tests first, then the handler, HTTP, MCP and the web app. Export the contracts when they change.
6. Test the normal path, the refusals and the isolation between two users.
7. Update the owning guide and the [index](README.md). [Check the documentation](#check-documentation-against-behaviour) and run the checks for every affected area.

## Documentation standard

- Keep one short guide per subject and describe current behaviour. History belongs in Git. Link to the owning guide and keep its [index entry](README.md) current. Document environment configuration only in [setup](setup.md).
- Use clear English, descriptive headings and relative links. Give runnable examples with synthetic values. Write commands from the repository root with the expected result.
- Keep secrets, personal data and machine names out of examples.
- Put completed checks in the [verification record](verification.md) and open ones in the [remaining work](future/README.md).

## Check documentation against behaviour

1. For instructions, check the affected steps against the relevant commands and tests. For product behaviour, trace the action from its entry points to the owning feature. Compare the guide with labels, requests, defaults, limits, permissions and stored data.
2. Verify a difference with the smallest safe local test. If the behaviour is right, correct the guide. If it is a defect, add a regression test and fix it.
3. Check other descriptions of the same behaviour in help text, CLI output, tool descriptions, the privacy statement and contracts.
4. Run the [documentation checks and drift checks for affected contracts](quality/local-verification.md#documentation-and-contracts). Report what stays unverified.

## Local checks

Select the commands for the [affected areas](quality/local-verification.md#choose-the-checks). Use the SDK in `global.json`, Node 24.15.0, Python 3.10+ and the checked-in locks. The first restore needs the network.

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
