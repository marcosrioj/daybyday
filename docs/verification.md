# Verification record

What was checked for the current state of the code, and what was not. Replace an entry when a newer run covers it. History stays in Git, and open checks stay in the [remaining work](future/README.md).

## Current state

Checked on December 28, 2026 on Linux x86-64 with synthetic data and disposable databases, containers and accounts. The one-time scripts ran from December 21 to 24.

| Check                                                                                     | Result                                                                                                                                                |
| ----------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------- |
| .NET suite (Release) on PostgreSQL 19, with the database permissions of the installed app | 1,474 passed, 12 skipped (they need an S3 service, the native fixture or a measurement switch)                                                        |
| Model drift for Security, Knowledge, Planning and Sms                                     | No pending change                                                                                                                                     |
| [Native drill](quality/local-verification.md#drills)                                      | Passed, including the central memory, a new encryption key and the [simulated text messages](#text-messages)                                          |
| Compose drill, ports 8081 (two hostnames) and 8082 (shared)                               | Passed, including the first admin command of the [setup guide](setup.md#4-make-the-first-admin) and signed text messages through the simulated tunnel |
| Export and isolated restore drill                                                         | Passed                                                                                                                                                |
| Command line and installer tests                                                          | 34 and 14 passed                                                                                                                                      |
| Web lint, types, locale, build and Vitest                                                 | Passed, 249 tests                                                                                                                                     |
| Playwright in Chromium, Firefox and WebKit                                                | 248 passed and 1 skipped in each. WebKit ran with the system libraries that it misses here unpacked in a temporary folder                             |
| Checks in a text in Chrome on an emulated Android phone, one-time script                  | With touches sent through the system and requests delayed by 150 to 1,000 ms, 30 of 30 quick taps were kept and the list did not move                 |
| The same on the native host in Chromium and WebKit, one-time script                       | Quick taps on a task, its steps, an answer and an event were saved. A change made elsewhere between two taps was never overwritten                    |
| Files attached in Chromium to the native host, one-time script                            | PDFs of 40 KB, 900 KB and 10 MB were saved, listed and downloaded unchanged                                                                           |
| Changes to several records in Chromium on the native host, one-time script                | Tasks, events and questions were changed, moved and deleted, and each change was undone in one step                                                   |
| Search in Chromium on the native host, same script                                        | It found a word of an answer and a task that had just been added                                                                                      |
| Undo of one task in Chromium on the native host, one-time script                          | A weekly task went back in one step after it was completed or deferred. After an edit elsewhere the undo was refused and changed nothing              |
| Contracts, documentation links and formatting                                             | Passed                                                                                                                                                |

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

## Text messages

Every message below was simulated, or was an answer or a signed request made up by the tests. **No request reached Twilio, and no phone got a text.**

| Checked with                                            | What                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| ------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Simulator, .NET suite                                   | Two owners who text the same person, two appointments with one person, a wrong role, line, phone or code, used and expired codes, late answers after a number changed hands, changed and deleted records, a choice that changes while a text waits, another phone, repeating tasks, words that look like commands, loops, blocked accounts, quiet hours, daylight-saving time, limits and budget, a new encryption key, removal and restore |
| Synthetic Twilio answers over the real SDK, .NET suite  | The exact requests, every class of answer, a busy provider, a lost answer, a crash after the request, two workers at once, reports before the answer, twice, late and out of order, error 21610, prices, the comparison of the lists and a stop while a message waits                                                                                                                                                                       |
| Signed synthetic requests, .NET suite and Compose drill | Signatures over the exact public address and every field, also unknown ones, both algorithms, a wrong secret, account, number or service, a changed field, a repeated delivery, another host, path or method, and requests that are too large                                                                                                                                                                                               |
| Opt-outs, .NET suite                                    | `STOP`, `START` and `HELP` and the French words, clear requests in other words, Twilio's own answer without a second one, all numbers of a service, an opt-out while messages are off, stopped, over budget or being sent, and a new consent afterwards                                                                                                                                                                                     |
| Browser tests in three engines and the native drill     | The whole way from the phone to the answer, with the four choices, consent, approval, drafts, delivery details, review, disconnecting and the admin page, on a phone and a wide screen                                                                                                                                                                                                                                                      |
| MCP over HTTP                                           | The three permissions, none of them by default or in an earlier connection, approval of a changed text, repeated keys, and no text message in the shared overview and search                                                                                                                                                                                                                                                                |

Prices, rules and the steps in the Twilio Console were compared with the public pages of Twilio on December 28, 2026. Nobody followed the steps in a real account.

## Not checked

- **Real text messages.** The [remaining work](future/README.md) lists what only a real account, two phones and Canadian carriers can show. The text of Canada's anti-spam law could not be read, because its sites refuse automated requests.
- **Some features in the containers.** The Compose and restore drills ran with the current images, migrations and grants. They do not open the public pages and do not try the assistant's name, sources, batches, undo, the central memory or a new encryption key. The .NET suite and the native drill cover these with the permissions of the installed app. No export was restored with the saved installation key.
- **An outside review of the encryption.** The design follows published guidance and the tests cover its rules. Nobody else has reviewed it.
- **Real providers.** No request reached Google, Gmail, Pub/Sub, OpenAI, Twilio or Cloudflare. Sign-in, sync, mail, sorting and text messages ran against synthetic answers.
- **A real assistant.** OAuth and MCP were exercised by test clients only. How well a model works with the shorter tool descriptions, follows the instructions about the central memory and saves what a person says is not measured, and neither is which clients show the form.
- **macOS, Safari, a real phone and screen readers.** Phones were checked with the WebKit engine and an emulated Android device only.
- **A store other than the bundled MinIO.**
- **Image vulnerability scans.** Trivy was not installed.
