# ECC review

The review used Limaple's `docs/ecc-practices.md`, `ecc-applicability.md`, `ecc-skill-inventory.csv` and `ecc-visual-ux-review.md` as references for ecc-universal 2.2.3 at [commit 4adeee6732a12d1540f49a4d50a38ce8c97f9a53](https://github.com/affaan-m/ECC/tree/4adeee6732a12d1540f49a4d50a38ce8c97f9a53). The upstream GitHub tree contained 328 files matching `skills/**/SKILL.md`. Limaple's inventory informed the initial selection. The review examined the structure of the entries below. It did not cover all 328 guides in full, install the package globally, run it automatically or copy the catalogue.

| Selection reviewed | Practices adopted | Evidence and limits |
|---|---|---|
| dotnet-patterns | Async operations, cancellation, dependency injection, validation and EF Core for all .NET database access | Restore, build, xUnit and [model checks for all four modules](../backend/tools/migration-tool.md#prepare-ef-core) |
| react-patterns and react-testing | Hooks, composition, forms, role-based queries and input limits | Vitest and lint |
| postgres-patterns | Pagination indexes, SCRAM, roles and transactions | Native PostgreSQL rehearsal. Index performance at scale remains unmeasured |
| docker-patterns | Images pinned by digest, least privilege, networks, volumes and build context | Compose configuration, utility tests and [recovery rehearsal](../verification.md) on Docker Desktop for Linux |
| e2e-testing | Disposable profiles and fixtures | Playwright browser tests and a separate HTTPS rehearsal |
| frontend-a11y | Semantic controls, focus, keyboard, motion and themes | [Interface review](../frontend/visual.md). Hands-on screen reader testing is pending |
| security-review | Secrets, origins, encryption, recovery path review and negative tests | [Threat model](../security/daybyday-threat-model.md), Trivy and synthetic tests. No external audit |
| tdd-workflow | Verifiable behaviour by layer and reproducible regressions | The suite grew during implementation. The review makes no claim of strict TDD or a particular coverage percentage |

The code review covered recovery, mount permissions, validation of the kit destination, network exposure and error handling before the local merge. Fixes included preserving routines during restoration, enforcing the MCP API limit, checking revisions and rolling back failed data key rotations. The project left out practices for marketing, SaaS, other providers' infrastructure, native mobile apps and autonomous agents. See [verification](../verification.md).
