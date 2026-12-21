# DayByDay agent instructions

## Before starting any task

Read these guides in order before planning changes, editing files or running project commands. This applies to every agent, including delegated work. Use the repository copy at the current revision.

1. Read the [root README](README.md) for scope and installation boundaries.
2. Read the [documentation index](docs/README.md), [execution guide](docs/execution-guide.md) and [behaviour change playbook](docs/behavior-change-playbook.md) to learn how the team works and documents changes.
3. Read the [daily workflow](docs/business/README.md), [architecture decision](docs/architecture/README.md), [backend conventions](docs/backend/patterns.md) and [frontend conventions](docs/frontend/README.md). Identify the feature that owns the behaviour, its data and its callers.
4. Read the guides for each affected area in the [work routing table](docs/execution-guide.md#choose-the-workstream). For persistence, solution layout or tooling, include the [migration guide](docs/backend/tools/migration-tool.md). Check the [verification record](docs/verification.md) and [remaining work](docs/future/README.md) before making claims about support.
5. Inspect `git status -sb`, the closest implementation and its tests. Identify existing user changes and preserve them. If documentation and code disagree, verify the behaviour with a focused test and correct the owning guide.

## Repository rules

- Keep generated reports and handoffs in `outputs/` local. Never stage or commit that directory. Check the [staged files](docs/quality/local-verification.md#local-outputs) before committing.
- Run builds, tests and security checks locally. Do not create, trigger or use GitHub Actions workflows. Follow the [local verification guide](docs/quality/local-verification.md).
- Write in English throughout the repository, including documentation, code, comments, UI copy, sample data, prompts, test fixtures, screenshots, commit messages and handoffs. The web interface uses Canadian English. Preserve user content and external protocol values.
- This is a local application whose only signed-in user is its owner. Planning rows carry a `user_id` column that holds the owner's fixed ID, so a later multi-user release needs no rewrite (see the [architecture decision](docs/architecture/README.md#decision-planning-data-is-local-and-carries-a-user-id)). Keep tenant discovery, per-tenant IDs and multi-database routing out of the design, and do not add multi-user behaviour before the [planned stage](docs/future/README.md#stage-3-multi-user-and-oauth). Treat credentials, vault contents, kit material, logs and backups as private. Use disposable data for tests.
- Keep HTTP handlers and notifications thin. Use one service dispatch per action, simple write results, bounded read projections, UTC instants and feature-owned contracts. Derive each project name from DayByDay, the ordered solution folders and the project name. Match the project directory, .csproj filename, assembly and root namespace. Append subdirectories to source namespaces. Keep package versions central and update locks with dependency changes.
- Use EF Core for every .NET database operation, including migrations and maintenance. Use the repository EF tool and the restricted migration process. Avoid application startup schema changes, ad hoc production SQL and editing released migrations. Keep backup compatibility and grants explicit.
- Maintain the owning guide and its index entry alongside a change. Use relative links, runnable examples and synthetic values. Separate observed results from assumptions and pending checks. Follow the [documentation standard](docs/execution-guide.md#documentation-standard).
- For every task, follow the [documentation sync check](docs/execution-guide.md#check-documentation-against-behaviour) before handing off. Compare the guides with the working code and each affected caller, including negative paths. Preserve established business behaviour unless a change is requested. When a guide conflicts with a working flow, verify the flow and fix the guide. Cover a confirmed defect with a regression test before changing it.
- Run `python3 -B tests/docs.py` and `git diff --check`. For affected API, MCP and UI contracts, run the corresponding [drift checks](docs/quality/local-verification.md#documentation-and-contracts). Report how documentation was verified, or explain why no documented behaviour changed. Flag unresolved differences explicitly.
- Run the checks for every affected boundary and report what ran, what changed and any remaining gaps. Keep credentials, private paths, raw provider responses and private screenshots out of test evidence.
