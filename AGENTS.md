# DayByDay agent instructions

## Choose the scope first

- **Questions and conversation.** Answer from available context. Look up only missing facts. Skip repository commands, builds and tests unless the answer requires them.
- **Git only.** Inspect `git status -sb`, relevant diffs and applicable rules. Confirm required checks. [Review staged files](docs/quality/local-verification.md#local-outputs) before committing and outgoing commits before pushing.
- **Changes.** Check `git status -sb`. Start with the [matching rows](docs/execution-guide.md#choose-the-guides) and the nearest implementation and tests. Identify the owner, data and callers. Use the [index](docs/README.md) to find a specific guide.

Search the current checkout for the sections you need. Summarize long output. Expand scope as dependencies emerge. Reuse readings, findings and successful checks from this session while their inputs and environment remain unchanged. Before claiming support, check the relevant [verification results](docs/verification.md) and [limitations](docs/future/README.md).

Delegate only when authorized and parallel work offers a clear benefit. Each agent follows these rules and reads only what its assignment requires.

## Safeguards

- Preserve user changes. Keep generated reports and handoffs local in `outputs/`. Never stage or commit that directory.
- Write everything in the repository in English, including examples, prompts, commits and handoffs. Use Canadian English in the UI. Preserve user content and protocol values.
- Keep credentials, vault contents, logs and backups private. Test with disposable synthetic data. Keep the [privacy statement](docs/security/privacy.md) accurate.
- All users share the same features. Any number can hold [admin](docs/security/README.md#accounts-and-roles) for administrative access only. Never single out a user in configuration. Require `user_id` on every user data row. Scope each request to one user through `ICurrentUser`.
- Save records in the database first. The web app and MCP use it. [Messages](docs/integrations/messages.md#what-is-saved) stores history, choices and results there. Each integration copies data between the database and one provider. Keep provider names, SDKs and formats behind [interfaces](docs/integrations/README.md#add-a-provider). Mailboxes remain authoritative for email. Access them only through providers and save email only with consent.
- Use EF Core for all .NET database work, including maintenance. Follow the [migration process](docs/backend/tools/migration-tool.md). Only [first admin setup](docs/setup.md#4-make-the-first-admin) permits manual production SQL. Store data files exclusively through [IObjectStore](docs/backend/object-storage.md).
- Document all [process state](docs/architecture/README.md#state-kept-in-the-process) and keep it safe to lose. Defer multi-server implementation.
- Put runtime settings in [Variables](docs/operations/admin.md#variables). Use environment variables only for host bootstrap and prefix them with `ENV_`.
- Preserve business behaviour unless asked to change it. Write a regression test before fixing a confirmed defect. Put behaviour in [command or query handlers](docs/backend/patterns.md#where-logic-lives). Fix architecture violations in code. Never weaken tests.

## Verify every change

- Follow the [documentation standard](docs/execution-guide.md#documentation-standard), maintain the owning guide and index entry, and [check documentation against behaviour](docs/execution-guide.md#check-documentation-against-behaviour).
- Run `python3 -B tests/docs.py`, `git diff --check` and [all checks for affected areas](docs/quality/local-verification.md#choose-the-checks), including API, MCP and UI contract checks where affected. Run builds, tests and security checks locally. Never create, trigger or use GitHub Actions.
- Report changes, checks, gaps and how you verified documentation or why documented behaviour is unchanged. Exclude secrets, private paths, raw provider responses and private screenshots from evidence.
