# Continuous verification

The [workflow](../../.github/workflows/verify.yml) uses `contents: read`, checks out code without persisting credentials and pins actions to the full commit SHAs of the listed versions. It uploads no logs, certificates, screenshots or backups. Tests use no provider accounts. The policy follows [GitHub's secure use guide](https://docs.github.com/en/actions/reference/security/secure-use).

| Trigger | Checks |
|---|---|
| Pull request, push to main or manual run | Linux with a pinned EF tool, locked restore and NuGet audit, Release build, xUnit, [EF model drift checks](../backend/tools/migration-tool.md#prepare-ef-core) for Planning, Security, Automation and Operations, formatting, infrastructure tests, agent onboarding and documentation links, npm ci, lint, English language checks, type checks, components, frontend build, npm audit and a Trivy secret scan of the checkout |
| Push to main or manual run | PostgreSQL 19.0 built on the runner, age 1.4.0, Playwright fixtures on all three browser engines, native HTTPS tests in Firefox and Chromium, isolated restore and vulnerability scans of all three container images |
| Manual run | Docker Compose rehearsal on Linux and .NET and frontend validation on a macOS 15 runner |

Once the workflow has been published with authorization, open **Actions → DayByDay → Run workflow** on GitHub and choose a trusted revision. Review each job individually. The macOS job skips Docker Desktop. The Docker rehearsal uses synthetic data and port 7443 on the runner. It checks MCP key reuse through the private connector network without starting cloudflared or publishing a public route. A download failure for dependencies or vulnerability data leaves the check inconclusive and blocks the job.

The [Trivy filesystem scan](https://trivy.dev/docs/latest/target/filesystem/) checks the current working tree for secrets and keeps its report in the runner's temporary directory. To reproduce a failure privately, run `trivy fs --scanners secret --exit-code 1 .` in a private terminal. Investigate findings and revoke exposed secrets. Keep findings out of public comments. The image scan requires an available vulnerability database and fails on HIGH or CRITICAL findings. Review packages, hashes, SHAs and images with each update. The runner builds PostgreSQL clients and server from the same major release.

Local verification on Linux included syntax checks with actionlint 1.7.12 and a Trivy 0.77.0 secret scan of the source available at review time. The scan excluded installed dependencies and build artifacts and found no secrets within that scope. The local review did not publish or run the workflow on GitHub. Execution evidence for the image scan and macOS job is still pending.
