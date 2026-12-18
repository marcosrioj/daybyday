# Verification record

## Local workspace and MCP release

Checks on Linux x86-64, 18 December 2026. Historical installation procedures and checks for the earlier database format remain in Git at revision `1c956cd`.

| Boundary    | Evidence                                                                                                                                                                                                                                                                                            |
| ----------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Backend     | Locked .NET Release restore and build. 107 application and 33 integration CLI tests passed using synthetic inputs. EF model checks and idempotent script generation passed for Security and Automation.                                                                                             |
| Native HTTP | [Native drill](../tests/native.sh) passed on an isolated PostgreSQL socket with fresh and repeat migration, direct local access, origin and CSRF checks, scoped MCP, activity reads and writes, and revocation.                                                                                     |
| Google      | Synthetic identity, grant, callback, task and calendar HTTP tests. Offline browser interception checked the Settings redirect. No real provider records were read or written.                                                                                                                       |
| Web         | Production build, lint, locale and type checks, 16 unit tests and 54 Playwright cases passed with disposable fixtures across Chromium, Firefox and WebKit.                                                                                                                                          |
| Deployment  | 15 CLI and 13 setup tests passed. [Compose drill](../devops/local/docker/test-compose.py) passed on Docker 29.8.2 and Compose 5.5.1 with a private peer-authenticated database, key issuance, rotation and revocation, simulated tunnel, activity persistence after restart and routine simulation. |
| Recovery    | [Export and restore](../devops/local/docker/test_restore.py) passed with two separate synthetic projects, offline restore, repeat migration and container and volume cleanup.                                                                                                                       |

## Deployment and external checks

- A separate backup of the earlier database was verified before recreation. Setup preserved the earlier volume and configuration. The updated release passed a subsequent normal update. The app publishes only `127.0.0.1:7443`. PostgreSQL and the single Docker connector were healthy, with the Linux connector service inactive and disabled. No Google grant or MCP key was installed.
- An isolated Chrome session opened Today directly on the installed build, the Google file picker, MCP settings with local and remote endpoints and no key, and Activity. No personal records, keys or callbacks were used.
- Both supported private port choices passed the synthetic Compose drill. For the existing public route, a TLS check with [public DNS](integrations/cloudflare-tunnel.md#check-dns-separately) received the expected 401 Bearer challenge for the MCP POST and 403 for the root, activity API and MCP management. The host's normal resolver returned name not found. The external check used no credentials.
- The source secret scan passed. After updating account packages and removing unused binaries, Trivy found no high or critical entries in the application image. The PostgreSQL image retained 71 high and one critical package finding without published fixes in the scanner database. The critical item concerns [libxml2 in Debian](https://security-tracker.debian.org/tracker/CVE-2026-6653). These are package findings. Exploitability in DayByDay was not assessed. PostgreSQL has no network listener. Track distribution updates and repeat the [scan](quality/local-verification.md#local-security-checks).

An authenticated external client, live Google consent, macOS, large histories and assistive technology require [separate verification](future/README.md). See [reproduction steps](quality/local-verification.md).
