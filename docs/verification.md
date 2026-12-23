# Verification record

What was checked for the current state of the code, and what was not. Replace an entry when a newer run covers it. History stays in Git, and open checks stay in the [remaining work](future/README.md).

## Current state

Checked from December 21 to 23, 2026 on Linux x86-64 with synthetic data and disposable databases, containers and accounts.

| Check                                                                      | Result                                                                                                                                   |
| -------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------- |
| .NET suite (Release), with the database permissions of the installed app   | 1,074 passed, 12 skipped (they need an S3 service, the native fixture or a measurement switch)                                           |
| Model drift for Security, Knowledge and Planning                           | No pending change                                                                                                                        |
| [Native drill](quality/local-verification.md#drills)                       | Passed, including the answers, rules, form and required read of the central memory                                                       |
| Compose drill, ports 8081 (two hostnames) and 8082 (shared)                | Passed, including the first admin command of the [setup guide](setup.md#4-make-the-first-admin)                                          |
| Export and isolated restore drill                                          | Passed                                                                                                                                   |
| Installer and command line tests                                           | 30 and 14 passed                                                                                                                         |
| Web lint, types, locale, build and Vitest                                  | Passed, 216 tests                                                                                                                        |
| Playwright in Chromium and Firefox                                         | 214 passed and 1 skipped in each                                                                                                         |
| Files attached in Chromium to the native host, one-time script             | PDFs of 40 KB, 900 KB and 10 MB were saved, listed and downloaded unchanged                                                              |
| Changes to several records in Chromium on the native host, one-time script | Tasks, events and questions were changed, moved and deleted, and each change was undone in one step                                      |
| Search in Chromium on the native host, same script                         | It found a word of an answer and a task that had just been added                                                                         |
| Undo of one task in Chromium on the native host, one-time script           | A weekly task went back in one step after it was completed or deferred. After an edit elsewhere the undo was refused and changed nothing |
| Contracts, documentation links and formatting                              | Passed, except for a double space that Prettier reports in [reading-source.ts](../apps/web/src/shared/lib/reading-source.ts)             |

## Not checked

- **The public pages in the container image.** `/privacy` and `/terms` came after the drills. The host tests, the production web build and the browser suite cover them, also without scripts.
- **The assistant's name in the containers.** The `agent` columns and their grant came after the Compose and restore drills. The native drill covers the migration, the grant and a restore.
- **Sources, meeting links, batches, undo, the mail permission, the activity of each record, the overview routes and the request limits in the containers.** They came after the same drills, and so did the move of every behaviour into a handler. They add no column and no grant. The .NET suite covers them on PostgreSQL with the permissions of the installed app, and the native drill covers MCP access and a restore.
- **The central memory in the containers.** Its two columns and their grants came after the same drills. The native drill covers the migration, the grants and a restore that brings the rules back.
- **Real providers.** No request reached Google, Gmail, Pub/Sub, OpenAI or Cloudflare. Sign-in, sync, mail and sorting ran against synthetic answers.
- **A real assistant.** OAuth and MCP were exercised by test clients only. How well a model works with the shorter tool descriptions, follows the instructions about the central memory and saves what a person says is not measured, and neither is which clients show the form.
- **WebKit.** The browser does not start on the test computer, because system libraries such as `libavif.so.16` are missing.
- **macOS, phones and screen readers.**
- **A store other than the bundled MinIO.**
- **Image vulnerability scans.** Trivy was not installed.
