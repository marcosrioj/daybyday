# Verification record

What was checked for the current state of the code, and what was not. Replace an entry when a newer run covers it. History stays in Git, and open checks stay in the [remaining work](future/README.md).

## Current state

Checked from December 21 to 24, 2026 on Linux x86-64 with synthetic data and disposable databases, containers and accounts.

| Check                                                                      | Result                                                                                                                                   |
| -------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------- |
| .NET suite (Release), with the database permissions of the installed app   | 1,150 passed, 12 skipped (they need an S3 service, the native fixture or a measurement switch)                                           |
| Model drift for Security, Knowledge and Planning                           | No pending change                                                                                                                        |
| [Native drill](quality/local-verification.md#drills)                       | Passed, including the answers, rules, form and required read of the central memory, and a new encryption key                             |
| Compose drill, ports 8081 (two hostnames) and 8082 (shared)                | Passed, including the first admin command of the [setup guide](setup.md#4-make-the-first-admin)                                          |
| Export and isolated restore drill                                          | Passed                                                                                                                                   |
| Installer and command line tests                                           | 30 and 14 passed                                                                                                                         |
| Web lint, types, locale, build and Vitest                                  | Passed, 236 tests                                                                                                                        |
| Playwright in Chromium, Firefox and WebKit                                 | 232 passed and 1 skipped in each. WebKit ran with the system libraries that it misses here unpacked in a temporary folder                |
| Checks in a text in Chrome on an emulated Android phone, one-time script   | With touches sent through the system and requests delayed by 150 to 1,000 ms, 30 of 30 quick taps were kept and the list did not move    |
| The same on the native host in Chromium and WebKit, one-time script        | Quick taps on a task, its steps, an answer and an event were saved. A change made elsewhere between two taps was never overwritten       |
| Files attached in Chromium to the native host, one-time script             | PDFs of 40 KB, 900 KB and 10 MB were saved, listed and downloaded unchanged                                                              |
| Changes to several records in Chromium on the native host, one-time script | Tasks, events and questions were changed, moved and deleted, and each change was undone in one step                                      |
| Search in Chromium on the native host, same script                         | It found a word of an answer and a task that had just been added                                                                         |
| Undo of one task in Chromium on the native host, one-time script           | A weekly task went back in one step after it was completed or deferred. After an edit elsewhere the undo was refused and changed nothing |
| Contracts, documentation links and formatting                              | Passed                                                                                                                                   |

## Encryption

- **A copy shows nothing.** With a key, no known text of the questions, answers, history or activity was found in the rows, in the saved backups or in a `pg_dump` taken from the native host. The dump did show a tag and the title of a task, as [documented](security/encryption.md#what-is-encrypted).
- **An installation from before.** A database with the earlier columns and plain rows was migrated, read as before and encrypted by the first key of its person.
- **A new key.** It was changed while an assistant kept saving answers and while another change ran, made to fail at the last step, used with the wrong installation key and followed by a restore of an earlier backup. No text was lost and the old key opened nothing.
- **The wrong installation key.** Questions were refused with the reason, in the browser and over MCP. A task was still saved in the browser. With the right key back everything was there.
- **Cost.** One person with 10,000 questions, which is the default limit, and 20,000 activity entries, on a computer with 22 cores:

| Action                         | Before encryption | Now      |
| ------------------------------ | ----------------- | -------- |
| A list by date, tag or state   | 3–14 ms           | 4–15 ms  |
| The A–Z order                  | 5 ms              | 61 ms    |
| A search                       | 6–19 ms           | 29–96 ms |
| A text filter of the activity  | 18–37 ms          | 88 ms    |
| 100 new questions in one batch | 789 ms            | 359 ms   |
| A new key for all of it        |                   | 2.3 s    |

A search opens about 21 MiB of text in memory. With 100,000 questions and 200,000 entries a search took up to 460 ms, the A–Z order 552 ms and a new key 20 s.

## Not checked

- **The public pages in the container image.** `/privacy` and `/terms` came after the drills. The host tests, the production web build and the browser suite cover them, also without scripts.
- **The assistant's name in the containers.** The `agent` columns and their grant came after the Compose and restore drills. The native drill covers the migration, the grant and a restore.
- **Sources, meeting links, batches, undo, the mail permission, the activity of each record, the overview routes and the request limits in the containers.** They came after the same drills, and so did the move of every behaviour into a handler. They add no column and no grant. The .NET suite covers them on PostgreSQL with the permissions of the installed app, and the native drill covers MCP access and a restore.
- **The central memory in the containers.** Its two columns and their grants came after the same drills. The native drill covers the migration, the grants and a restore that brings the rules back.
- **Encryption in the containers.** Its columns and grants came after the Compose and restore drills, and so did the text about `app/vault-key` in `./daybyday backup` and `restore`. The native drill covers the migrations, the grants, a new key and a restore of a backup from before it. No export was restored with the saved installation key.
- **An outside review of the encryption.** The design follows published guidance and the tests cover its rules. Nobody else has reviewed it.
- **Real providers.** No request reached Google, Gmail, Pub/Sub, OpenAI or Cloudflare. Sign-in, sync, mail and sorting ran against synthetic answers.
- **Saved files and the attachment limits of email on PostgreSQL 19.** Attaching a file by its ID and the two variables for its limits came after the runs above. The .NET suite ran with it on PostgreSQL 16, where 7 tests fail with and without the change because that version lacks the `pg_unicode_fast` collation. The files came from synthetic answers, and the drills were not repeated.
- **A real assistant.** OAuth and MCP were exercised by test clients only. How well a model works with the shorter tool descriptions, follows the instructions about the central memory and saves what a person says is not measured, and neither is which clients show the form.
- **macOS, Safari, a real phone and screen readers.** Phones were checked with the WebKit engine and an emulated Android device only.
- **A store other than the bundled MinIO.**
- **Image vulnerability scans.** Trivy was not installed.
