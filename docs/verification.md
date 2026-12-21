# Verification record

## Local tasks and events, checklists, history, attachments and Google import

Linux, 21 December 2026, after `8947665`, with the changes not yet committed. Every record is synthetic. No live Google, Gmail or PostgreSQL service and none of the owner's data was used. Tests that need a database start a disposable PostgreSQL 19 on a private socket from `.tools/postgres`. The [architecture decision](architecture/README.md#decision-planning-data-is-local-and-carries-a-user-id) and the [Google import](integrations/google-calendar.md#import-from-google) describe the change.

- **Observed.** The Release build passed without warnings. All 714 integration tests and 33 tool tests passed, with one skipped (the native HTTPS fixture). The new tests cover local tasks and events (paging, filters, patches, recurrence, daylight saving), checklist items and natural-key upserts that keep the checked state, version history and undo (including batches, a blocked undo and a LIFO undo), attachments, question patches and history, the idempotent Google import with a dry run, the planner tools through the MCP transport over real services, and the archive version 4 round trip with reference checks. `tests/native.sh` passed on a disposable database: grants for the planning tables and `knowledge.question_versions`, fresh and upgraded installations, and a Settings restore that brought back a deleted task and event. The web app passed lint, the locale check, 184 unit tests, the type check, the build and 154 Playwright scenarios in Chromium. `./ef migrations-check` reported no drift for Security, Knowledge and Planning. `python3 -B tests/docs.py`, `git diff --check`, `./format --check`, the OpenAPI drift test and the client contract test passed.
- **Assumptions.** The importer was tested against fake Google responses. Its matching of repeating tasks (by list, title and scheduled date) and of events read with `singleEvents=false` was not run against Google. Restoring a version 4 archive was exercised through the native drill with one task and one event, not with a large collection or near the 32 MiB limit.
- **Not verified.** Firefox and WebKit scenarios, a phone, the Compose drills, a live Google import, a real MCP client against the new tools and the timing of `task_items_batch_upsert` at its limits. The web app still loads the task list in one request (bounded at 5,000) and filters in the browser, while the REST `search` and MCP list tools filter and page in PostgreSQL. Two-way sync, multi-user access and OAuth are [not built](future/README.md#stage-2-optional-google-sync).
- **Contract changes to know about.** The planning HTTP routes keep their `google-tasks` names. `task_update`, `event_update` and `question_update` are patches and still accept a complete request. Task and event descriptions may hold 200,000 characters. Archives are version 4 and versions 1 to 3 stay readable. Question and task history keeps overwritten text so that an undo can restore it, so archives hold it too.

## MCP filters, batches, idempotency, structured errors and a daily overview

Linux, 21 December 2026, after `643bc65`, with the changes not yet committed. All records are synthetic and no live Google, Gmail or PostgreSQL service was used. The [MCP guide](integrations/mcp.md) now describes `tasks_list` filters, `task_get`, `events_list` search, four batch tools, [idempotency keys](integrations/mcp.md#idempotency-keys), [error codes and output schemas](integrations/mcp.md#errors-limits-and-schemas), the [request quota](integrations/mcp.md#batches-and-the-request-quota) and the three [overview tools](integrations/mcp.md#daily-overview-search-and-changes).

- **Observed.** The Release build passed without warnings. All 652 integration tests and 33 tool tests passed, with one skipped (the native HTTPS fixture). The new tests cover the task filters against the unfiltered list, 100-item batches with one stale etag, the 429 body and `Retry-After`, key replay and reuse, the structured error codes, the published input limits, every tool's output schema, the overview tools for each scope and the change cursor (valid at six days, expired at eight). The OpenAPI document did not change. `python3 -B tests/docs.py`, `git diff --check`, Prettier, `dotnet format` and CSharpier passed. The locked restore, the migration check ("No changes have been made to the model since the last migration"), frontend lint, TypeScript and 184 unit tests passed.
- **Assumptions.** Google Tasks keeps no history and no creation time, so `changes_since` reports the intermediate steps of a task only for calls made through DayByDay, taken from the activity log. A task changed directly in Google shows only its last state. This was tested with doubles, not with Google. A batch of 100 task updates makes up to 200 Google requests and was not timed against Google. The question search folds Latin letters with PostgreSQL `translate()`. Only the generated SQL was inspected offline.
- **Not verified.** Ruff was not installed, so the Python formatter check did not run. The native HTTPS drill, the Compose drills, a live Google or Gmail account, a real PostgreSQL search with accented text and an external MCP client were not run. The `updatedMin` and `showDeleted` change feeds are unverified against Google and need a disposable account. Task checklists stay Markdown: no task-item record or Google subtask exists.

## Mail sorting adds a preparation checklist and a leaner request

Linux, 20 December 2026, after `a0c9120`. The [triage prompt](../dotnet/DayByDay.Mail.Business.Message/Sync/MailTriage.cs) is now `mail_triage_v5`. A task or event can carry a short **Prepare** checklist when the email asks the owner to bring, read, gather, complete or arrange something beforehand. The [sorting guide](integrations/gmail.md#how-daybyday-sorts-a-message) describes the rule, where the checklist lands in the description and how the [reader](frontend/README.md#complete-from-a-checklist) treats it. Every record, address and message in the checks is synthetic.

- **Checklist.** The strict schema gained a nullable `preparation` field after `notes`. The instructions ask for Markdown `- [ ]` lines in the email's language, at most five items, only for what the email asks for or says the owner will need and the other fields do not already say. Otherwise the model returns null, and generic advice is banned. The app cleans the text, limits it to 1,200 characters, drops it for an ignored message, accepts an answer without the field and adds it between the notes and the sender details under a **Prepare** label. A record without a checklist is unchanged.
- **What the prompt costs.** No tokenizer was available offline, so sizes are characters and words, not tokens. The instructions went from 6,236 to 6,635 characters and from 1,067 to 1,149 words. The new rule is 483 characters. Without it the text is 85 characters shorter than before, from trimming repeated words and from sending each line of the prompt as one line. Version 4 sent 71 line breaks and 42 of them were followed by two spaces. Version 5 sends 22 line breaks and no indentation. The instructions are therefore 6% longer than before, and the request is not cheaper for a message without long links.
- **Long links.** A web address keeps its host. When more than 40 characters follow it, only 20 stay. On synthetic text a message with one 345-character tracking link went from 438 to 147 characters. Five tracking links went from 1,239 to 289. A short Calendly link stayed at 83. The change saves cost and is not redaction. The instructions already forbid copying a link.
- **Rules kept.** Only four sentences lost repeated words, in the untrusted-data paragraph, the forwarded request and the hiring exception, and three lines name the new field. A [table of 67 rule phrases](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailTriageTests.cs) covers every sentence of version 4, the security rules and the new rule. Removing one phrase on purpose failed the test and named the rule, and restoring it passed. Filters, the decision parsing, the date checks and the notification path are unchanged.

Checks that ran:

- The Release build passed without warnings. All 573 integration tests and 33 tool tests passed, including the 113 mail tests and the OpenAPI and MCP discovery checks. One test was skipped: the native HTTPS fixture runs only through `tests/native.sh`. The 25 triage tests cover the rule table, the schema, the unwrapped instructions and their size budget, the checklist in a task, an event and an ignored message, links at the edge of the limit, trailing punctuation, a cut that would split an emoji, and a link-heavy message.
- `python3 -B tests/docs.py` verified 28 guides, 1,184 relative links and 9 JSON examples. `git diff --check`, Prettier on the changed guides, Ruff, `dotnet format` and CSharpier passed. The repository-wide Prettier check still reports the former component review (now the [interface guide](frontend/interface-guide.md)), which this change did not touch and which is already unformatted at `a0c9120`.
- The guides were compared with the code for the limits (40 and 20 characters for links, 1,200 for the checklist, 2,000 for notes, five items), the **Prepare** label, its position in the description and the checklist behaviour in the reader.

Not verified: no model ran with this prompt, and no API contract, frontend source, schema or migration changed, so the native and Compose drills and the web suites were not repeated. Whether it leaves the checklist out when nothing needs preparing, keeps it short and still sorts every earlier case is a [live check](future/README.md). Two ways to shorten the request further were not built. Sending the hiring rules only to mail that looks like hiring would cut about a third of the instructions on other mail, but a missed hiring email would lose a task. Longer prompt-cache retention would need a new request option, which was not checked against either connection.

## Questions with Tags, Activity, Settings, page status and Today

Linux, 20 December 2026, after `90e6b80`. The web interface only changed. No .NET code, API contract or MCP tool changed. All records are synthetic.

- **Questions and Tags** are one **Questions** page. Tags live in a panel beside the rows, and each tag keeps view, rename and delete. The Tags menu item and page are gone, and the old `#/tags` addresses open Today. Tag records open at `#/questions/tag/view/<id>`.
- **Activity** shows rows with a status that always has an icon, a word and a colour, plus status buttons with counts and a **Changes only** button. **Settings** moved the theme choice into **Preferences → Appearance**. Below 1280 px its sections form one row of tabs that scrolls sideways and keeps the open tab in view.
- **Page status** reads **Page N of M** when a total or the last page is known and **Page N of M+** while a server list may continue. A progress bar, the row range and, on phones, **Previous** and **Next** beside the status complete the controls. Activity, Questions, tags and backups report no total, so their count is a minimum until the last page loads. An exact total would need an API change and was not made.
- **Today** groups its numbers into **Tasks**, **Events** and **Questions**. A **Questions** board shows the questions added in each of the last seven days, the ones that need an answer and the newest ones. It also appears with Google disconnected.

Checks that ran:

- TypeScript, ESLint, Prettier, the locale check and the production build passed.
- 182 component and unit tests passed, including the page count rules and the minimum shown for server lists, and the OpenAPI client check.
- The Playwright suite passed on Chromium and Firefox against the production build: 290 scenarios in the final run, after the last edit. New files cover [Today questions](../apps/web/tests/today-questions.spec.ts), [Settings tabs](../apps/web/tests/settings-layout.spec.ts) and [Questions](../apps/web/tests/questions-page.spec.ts). The page status scenario sits in [pagination](../apps/web/tests/pagination.spec.ts). They check fit at 320, 360, 820 and 1440 px, the unanswered filter reached from Today, and a failed question request with a retry.
- A first full run found two failures. At 320 px the first and last page buttons had been hidden, which broke jumping to the last page. They were restored and the full run was repeated.
- Screenshots in the [visual review](frontend/visual.md) were regenerated from that run. The light, dark, phone, tablet and desktop layouts were also inspected in the local sample-data demo, including long titles and many tags.
- `python3 -B tests/docs.py` and `git diff --check` passed.

Not verified: WebKit still cannot start here because `libavif.so.16` is missing. The .NET suites, the OpenAPI document check and the MCP scope check were not run, since no backend file changed. The question counts on Today come from the first 100 recent questions, so a heavy week of edits can hide older additions, and the board then shows a `+`. These checks ran against the production build served from the repository, not against the installed application.

## Calendar by week with clear kinds

Linux, 20 December 2026, after `90e6b80`. [Calendar](frontend/README.md#today-and-upcoming-events) lost its **List · 30 days**, **Upcoming**, **Day**, **Week** and **Tasks** links. It opens on the current week, Monday to Sunday. A day button narrows the list to that day and a second choice restores the week, so week navigation is unchanged. All records are synthetic.

Events, tasks, overdue tasks and new tasks now carry a label, an icon and a colour in the rows, the day buttons and the shortcut buttons. Overdue tasks form a panel above the days while today is in view. **New** means a successful create entry in Activity within the last 2 hours, because Google Tasks reports no creation time. Tasks added directly in Google Tasks are therefore never marked.

Checks that ran:

- TypeScript, ESLint, Prettier, the locale check and the production build passed.
- 179 component and unit tests passed, including the new week, overdue-day and **New** period rules.
- The Playwright suite passed on Chromium and Firefox against the production build. A [new scenario file](../apps/web/tests/calendar-week.spec.ts) covers choosing and clearing a day, week navigation, keeping the day after opening a record, the four labels, the day counts, the shortcut buttons and a 360 px phone. The older scenarios were rewritten for the removed links.
- Screenshots in the [visual review](frontend/visual.md) were regenerated from that run, and a light, dark and phone layout was inspected in the local sample-data demo.

Not verified: WebKit still cannot start on this machine because `libavif.so.16` is missing. The two-hour window was checked against a fixed clock, not over real elapsed time. The installed application was not updated, because `./setup.sh` needs an interactive terminal.

## One Calendar for events and tasks

Linux, 20 December 2026, after `d997416`. The [frontend guide](frontend/README.md#today-and-upcoming-events) describes the merged screen. Today no longer lists Today and overdue, Today's agenda or Future tasks. The separate Inbox and Tasks pages are gone, and their addresses open Today. All records are synthetic.

Calendar now plans Google Calendar events and Google Tasks in the same day panels. The **Tasks** view keeps the period chips, the **No date** panel, list, status and sort controls, selection with bulk actions, **Check schedules**, quick add and pagination from the old pages. A usability review applied progressive disclosure, visible filters, one **Select** mode, distinct icons and text for events and tasks, and an empty state that explains how to add either. The review used two public guides as reading material only. No skill was installed.

Checks that ran:

- TypeScript, ESLint, Prettier, the locale check and the production build passed.
- 176 component and unit tests passed.
- 254 Playwright scenarios passed on Chromium and Firefox against the production build, covering the old Tasks and Inbox paths, selection across pages, bulk actions, schedule checks, record details and return links.
- The documentation check and `git diff --check` passed. Screenshots in the [visual review](frontend/visual.md) were regenerated from that run.

Not verified: WebKit could not start on this machine because `libavif.so.16` is missing, so Safari layout was not checked. The merged screen was checked with synthetic data and mocked Google responses, not with a live Google account.

## Mobile notification worker on the installed host

Linux, 20 December 2026, after `49a814b`. Following a private export and a normal update, both browser origins served the new client but returned HTTP 401 for `/notification-worker.js`. The loopback Playwright preview served the worker without the host's static file restrictions.

Two [browser access tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/BrowserAccessTests.cs) reproduced that response before the fix. The [host](backend/README.md#owner-sessions) now allows the exact script path on the local and public browser origins. Both tests passed, including denial of the script on the machine hostname and rejection of anonymous requests for the notification list and an unrelated script. The Release build, 565 integration tests, 33 CLI tests and the OpenAPI, TypeScript and MCP scope checks passed.

## Notifications for tasks and events created from Gmail

Linux, 20 December 2026, after `643a528`. The [notification guide](frontend/README.md#notifications) and [API guide](backend/README.md#mail-notifications) describe the new bell, browser permission and shared read status.

- The Release build, 563 integration tests and 33 CLI tests passed. The separate [native HTTPS drill](execution-guide.md#disposable-native-integration) passed with fresh and upgraded databases. Both EF models, the OpenAPI export, generated client and MCP scope checks passed. The [mail tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailReceiveTests.cs) exercise duplicate delivery, a failed write, an existing event, a damaged notification file, retention and a concurrent arrival during a read.
- Lint, TypeScript, Canadian English, 178 frontend unit tests and the production build passed. The main JavaScript bundle still exceeds 500 kB. Formatting, documentation and whitespace checks passed.
- A [browser regression test](../apps/web/tests/notifications.spec.ts) reproduced a system alert opening a second dialog over a creation draft. Selecting an alert now preserves the current dialog. The tests simulate permission decisions, visibility and system delivery, register the mobile worker and check the rendered [desktop and phone layouts](frontend/visual.md#chromium-captures). The reload test now checks the restored dialog directly.
- An earlier run missed a checklist reorder and timed out waiting for tag suggestions in WebKit. Both passed in the final run of all 381 Playwright cases across Chromium, Firefox and WebKit, including 30 notification cases. The preview used an isolated loopback port and temporary local WebKit libraries.
- The 26 operations and 14 launcher tests, both disposable Compose configurations and the isolated backup and restore drill passed. The source secret scan and offline Trivy checks found no secrets or high or critical findings in frontend dependencies or the application image. The PostgreSQL image retained 73 high findings and one critical finding in `libxml2`. Results reflect the local vulnerability database.

Live Gmail delivery, OpenAI review, Google writes and on-device alerts with real permissions remain [separate checks](future/README.md).

## Direct navigation for one owner

Linux, 20 December 2026, after `f99cdcb`. The [navigation tests](../apps/web/tests/shell.spec.ts) detected the old workspace controls before their removal. The sidebar and mobile drawer now lead directly to [Settings](frontend/README.md#navigation-and-themes). Checks covered Google, MCP access, backups, the disconnected owner menu, search and Back. The local demo also opened Google settings from an unavailable task list. The [updated captures](frontend/visual.md#chromium-captures) use synthetic records.

- Lint, Canadian English, TypeScript, 178 unit tests and the production build passed on Node 24.15.0. The main JavaScript chunk still exceeds 500 kB. The OpenAPI, generated TypeScript and MCP scope checks passed. The local Trivy source secret scan and offline frontend check for high and critical vulnerabilities passed.
- All 351 Playwright cases passed with simulated providers. Chromium and Firefox ran against an isolated loopback preview. WebKit initially failed to launch because it could not load a shared library. All 117 WebKit cases passed on a separate preview with temporary local libraries.

## Checkboxes in table cells

Linux, 20 December 2026, after `dbc4716`. Three [table regression tests](../apps/web/tests/reading-table.test.tsx) reproduced the missing controls and incomplete progress count. The [formatted text guide](frontend/README.md#edit-formatted-text) now includes a mixed list and table example. Checks cover formatting, quoted CSV and TSV cells, uppercase markers, filtered and sorted writes, read-only controls, rejected changes, undo and the distinction between checkboxes, code and links.

- All 178 frontend unit tests, lint, Canadian English, TypeScript and the production build passed. The main JavaScript chunk still exceeds 500 kB. The 72 selected Release tests passed, including OpenAPI, MCP scope discovery, Google Tasks, Calendar and question rules. The TypeScript contract check and Trivy source secret scan passed.
- All 351 Playwright cases passed in Chromium, Firefox and WebKit with simulated providers. A [task test](../apps/web/tests/reading-writes.spec.ts) checked, unchecked and reversed an edit on a sorted and filtered table. A [mobile answer test](../apps/web/tests/reading-edits.spec.ts) confirmed that the check survived reloading at 360 px. The guide, formatting and diff checks passed.

## Interactive descriptions and answers

Linux, 20 December 2026. The [formatted text guide](frontend/README.md#edit-formatted-text) describes editing the original task description, event description or local answer. [Mobile editing tests](../apps/web/tests/reading-edits.spec.ts) exercise dates, JSON, keyboard reordering, filtered cells and row changes. [Write tests](../apps/web/tests/reading-writes.spec.ts) cover read-only tasks, shared occurrences, revision conflicts, delayed responses, optional completion and undo. Browser tests use simulated HTTP responses. [Live Google and physical phone checks](future/README.md) remain open.

- A bookmarked editor opened the details page in WebKit. A [regression test](../apps/web/tests/record-details.test.tsx) reproduced a task query resolving before the workspace updated its list. The editor now reads the task, siblings and loading state from the same query result.
- An earlier browser run passed 347 of 348 cases. In Chromium the phone test pressed an arrow key while the previous save still disabled the reorder button. The test now waits for the button to be enabled. The phone and bookmark scenarios each passed three consecutive runs in Chromium, Firefox and WebKit, for 18 passes.
- Lint, Canadian English, TypeScript, 173 unit tests and the production build passed. The main JavaScript chunk still exceeds 500 kB. All 72 selected Release tests passed for Google Tasks, Calendar, question rules, OpenAPI and MCP scope discovery. The TypeScript contract check, npm audit and Trivy source secret scan passed. The offline guide check, formatting checks for changed files and diff check passed.

### Installed release

Linux, 20 December 2026, after `e118a67`. The [normal update](operations/README.md#daily-operation) followed a private database export with a catalogue check. Setup rebuilt the images and restarted the existing installation. The local HTTPS check passed. PostgreSQL and the Docker connector reported healthy.

- The final full Playwright run passed all 348 cases across Chromium, Firefox and WebKit. All 173 frontend unit tests passed again, including the TypeScript contract check.
- Local and public HTTPS served the tested entry page and identical copies of the main JavaScript, CSS, formatted text, planning details and question details bundles. Both questions endpoints rejected unauthenticated reads with HTTP 401. Public HTTP redirected to HTTPS with 301. A clean Chromium profile displayed the enabled Google sign-in button. The public MCP root returned its 401 Bearer challenge. These checks used the installed computer and stopped before Google sign-in.
- The existing Release build passed 548 integration tests and 33 CLI tests. The [disposable native HTTPS drill](execution-guide.md#disposable-native-integration) ran the separate host fixture, including migrations, sign-in, scoped access and recovery. All 26 operations tests and 14 installer tests passed.
- Both [disposable Compose drills](execution-guide.md#disposable-compose-drill) passed with synthetic sign-in and signed pushes on separate and shared hostnames. The isolated export, restore and repeat migration passed with synthetic records. The installation's private export stayed offline.
- The offline Trivy image scan reported no high or critical findings in the application. The PostgreSQL image retained 73 high findings and one critical finding in `libxml2`. The local vulnerability database listed no fixed versions for those findings.

## Owner sign-in and browser tunnel

### Corrected hostname and HTTP entry

Linux, 20 December 2026, after `a4ed68b`. The [current hostname](integrations/cloudflare-tunnel.md#correct-a-saved-browser-hostname) is `daybyday.marcoslima.ca`. The earlier spelling in the historical results below was incorrect. The published hostname matched the machine route while the saved browser setting and running app used the other spelling. A public HTTPS GET returned 403 `invalid_origin` before correcting the browser setting. Only the application container restarted. The existing connector and PostgreSQL remained running.

- A regression test reproduced the remaining HTTP 403 before the [entry redirect](integrations/cloudflare-tunnel.md#use-standard-browser-ports) was implemented. The Release build, 548 integration and 33 CLI tests, the separate native HTTPS drill, 26 operations tests, 14 setup tests, OpenAPI, TypeScript and MCP contract checks passed. Both disposable Compose drills passed for HTTP and HTTPS, separate and shared hostnames, synthetic consent, protected APIs, MCP and signed pushes. The isolated export, restore and repeat migration passed. All 24 simulated sign-in browser cases passed. Formatting, guide and diff checks passed.
- From the installed computer through the public Cloudflare route, HTTP returned 301 to the correct HTTPS root. HTTPS returned 200 and a fresh Chrome profile displayed **Sign in with Google**. The unauthenticated HTTPS questions API returned JSON 401, HTTP session access returned 403 and the MCP root POST returned its 401 Bearer challenge. Local HTTPS passed. Chrome blocked an analytics script and an embedded font under the existing content security policy. The sign-in control rendered.
- The live checks stopped before Google authorization. A second network, the registered Google callback, authenticated use and live Pub/Sub delivery remain [pending](future/README.md).

### Guided setup defaults

Linux, 20 December 2026. After changing the [installer default](operations/README.md#guided-production-installation), all 26 operations tests and 14 launcher tests passed. With synthetic installation files and simulated Docker operations, setup selected `daybayday.marcoslima.ca` for new and existing connectors. Local-only installs, explicit opt-outs, custom hostnames, recreation, cancellation, a failed build and an opt-out during a build were covered. Rendering the Compose configuration confirmed the existing machine hostname and private port were preserved. The native HTTPS drill, OpenAPI, TypeScript and MCP discovery checks passed. Documentation, formatting and diff checks passed for the changed files.

Docker Desktop was stopped during this follow-up. Both Compose drills and the isolated restore stopped at the engine check. The earlier container runs below cover the application and connector before the setup default changed. No live installation or external settings changed during this follow-up.

### Application and connector checks

Linux, 20 December 2026. The [browser access tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/BrowserAccessTests.cs) exercise ASP.NET Core routing, synthetic signed Google responses, revocation, absolute expiry, both origins, the OpenAPI route inventory and an unannotated endpoint. [Google connection tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/GoogleConnectionTests.cs) cover identity, consent, concurrent attempts, corruption and legacy credentials. These are local simulations. [Live access checks](future/README.md) remain separate.

- Locked restore, Release build, 547 integration tests and 33 CLI tests passed on .NET SDK 11.0.101. Both EF model checks passed. The [contract checks](quality/local-verification.md#documentation-and-contracts) passed for all 53 HTTP operations, generated TypeScript and MCP discovery. A regression test caught a trailing slash bypassing the login attempt limit. The limiter now uses the matched action.
- The [native HTTPS drill](execution-guide.md#disposable-native-integration) ran the host fixture skipped by the ordinary suite. Fresh and repeat migrations, upgrades, database permissions, browser sign-in, scoped scripts, MCP, backups and recovery passed on disposable PostgreSQL. All 22 operations and 13 setup tests passed.
- Both [Compose drills](execution-guide.md#disposable-compose-drill) and the isolated export and restore passed on Docker 29.8.2 and Compose 5.5.1. A disposable relay exercised distinct hostnames on 8081 and a shared hostname on 8082, with web access initially disabled. Synthetic owner sign-in, disconnect, restart, sign-out, machine challenges, scoped scripts and signed push checks passed without live credentials. The push used a synthetic subscription with no active watch.
- On Node 24.15.0, lint, Canadian English, type checks, 138 unit tests and the production build passed. The existing JavaScript chunk warning above 500 kB remains. All 324 Playwright cases passed across the full run and a 39-case rerun after correcting a test fixture and retrying timeouts. The rerun included all 24 sign-in cases on Chromium, Firefox and WebKit with simulated local and public origins.
- Trivy 0.77.0 passed the source secret scan. The offline scan with the local vulnerability database found no high or critical issues in the application image or frontend lockfile including development dependencies. The PostgreSQL image retained 73 high findings and one critical finding in `libxml2` with no fixed versions listed. Automatic approval review blocked the online npm audit because it would transmit dependency metadata to the registry.
- Formatting, lint and diff checks passed. The offline documentation check covered 28 guides, 1,056 relative links and eight JSON examples. Public DNS returned `NXDOMAIN` for `daybayday.marcoslima.ca` at the time of the check. [Register the redirects, publish the hostname and verify from another network](integrations/cloudflare-tunnel.md#enable-browser-access). Live Google, Cloudflare routing, edge caching and Pub/Sub delivery remain unverified.

## Documentation and contract review

Linux x86-64, 19–20 December 2026, following `66dbe5a`. The review compared the root instructions and 28 guides with the implementation, generated contracts and tests. Of 42 discrepancies, 23 needed only guide, example or screenshot updates. The other 19 also involved a defect, contract metadata, help text or a tool description. Existing planning, mail classification and history rules remain in effect. These are the decisions for the original review IDs.

| Review items               | Decision and evidence                                                                                                                                                                                                                                                                                                                                                                                                                        |
| -------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| D01, D28                   | [Mail redelivery](integrations/gmail.md#notification-handling) saves progress between passes. [Synthetic tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailReceiveTests.cs) cover 201 messages, six pages, 602 messages in one record, time limits, duplicate delivery and rejected page tokens. The first full run exposed two test fixtures that assumed a first-page token. Both now handle its absence. |
| D02, D15, D30, D38, D39    | [Mail and OpenAI settings](frontend/README.md#mail-and-openai) warn about unconfirmed revocation and preserve typed values across a failed refresh. The guide covers panel selection, action labels, reasoning levels and failure cards.                                                                                                                                                                                                     |
| D03–D05, D12–D14           | [Backup checks](../tests/backup_checks.py) cover maximum Pub/Sub paths, damaged settings, records-only safety copies and a failure after writing Mail. Recovery protects unreadable originals and attempts both settings files independently. [File rollback](operations/recovery.md#if-a-restore-fails) remains best effort. Offline model checks do not establish availability.                                                            |
| D06, D07, D18, D29         | Kept [draft comparisons](integrations/gmail.md#activity-and-linked-records), mail source text and per-pass attribution. Synthetic inputs confirmed that a draft quote can enter history and links can reach event notes. Documented [data sent and retained](security/README.md#what-remains-visible) and the limits of prompt instructions.                                                                                                 |
| D08, D16, D17              | Aligned the connector descriptions, CLI and setup guidance with [MCP and signed Gmail pushes](integrations/cloudflare-tunnel.md), optional Gmail consent and [local reads and writes](integrations/openai.md#storage-and-access).                                                                                                                                                                                                            |
| D09–D11                    | Regenerated the 50 HTTP operations and client types. [Local HTTP tests](../tests/http_checks.py) check missing delete fields. [Question tests](../tests/question_checks.py) exercise an omitted answer. Added [checks for drift](quality/local-verification.md#documentation-and-contracts) in OpenAPI, TypeScript and MCP discovery for all 38 tools across nine scopes.                                                                    |
| D19–D24, D26, D27, D31–D37 | Kept [mail semantics](integrations/gmail.md) for recipients, forwarding, watch setup, dates, links, label limits, uploads, errors and headers. Corrected directions for Activity and [token renewal](integrations/chatgpt.md).                                                                                                                                                                                                               |
| D25, D40–D42               | Clarified [day completion eligibility](integrations/google-calendar.md#verify-the-next-task-before-completing-this-day). Prevented partial HTTPS links inside unsupported URLs. Refreshed six [Settings captures](frontend/visual.md#chromium-captures) and linked the [current tests](architecture/reference-map.md#other-references).                                                                                                      |

### Local results

- Locked restore and the Release build passed with .NET SDK 11.0.101. All 506 integration and 33 CLI tests passed. Both EF Core model checks reported no changes. The [native drill](execution-guide.md#disposable-native-integration) passed fresh and repeat migrations, upgrades, grants, HTTP and recovery on disposable PostgreSQL.
- All 19 operations and 13 setup tests passed. The two [Compose drills](execution-guide.md#disposable-compose-drill) on connector ports 8081 and 8082 and the isolated export and restore passed. The runs used temporary image tags and synthetic installations. A final wording change to MCP tool descriptions and attachment errors was checked by rebuilding and rerunning the .NET suites.
- On Node 24.15.0, lint, Canadian English, type checking, all 135 unit tests and the production build passed. The existing warning for a JavaScript chunk above 500 kB remains. All 300 browser cases passed across Chromium, Firefox and WebKit. Two isolated previews avoided a Vite lock conflict. WebKit used temporary libraries. The final production bundle matched the tested files.
- The npm audit and Trivy 0.77.0 source secret scan passed. With the local vulnerability database dated 20 December UTC, Trivy reported no high or critical findings for the application image. The PostgreSQL image retained 73 high findings and one critical finding in `libxml2`. No fixed versions were listed.
- The offline documentation check covered the index, relative links, anchors and eight JSON examples. The diff check passed. Prettier initially flagged a local Markdown output. After excluding [local outputs](quality/local-verification.md#local-outputs) from Git and Prettier, the complete `./format --check` passed. The Git index contained no files under `outputs/`.

No personal installation, live Google or OpenAI account or public connector was exercised. Inbox uses the first returned list in the synthetic test. A direct calendar read uses per-event rules and assumes a writable primary calendar. The corresponding provider checks, interrupted file recovery and physical device testing remain in [remaining work](future/README.md).

## Question and tag navigation

Linux x86-64, 19 December 2026, following `421bc82`. [Questions and Tags](frontend/README.md#question-and-tag-details) share the task and event pattern for lists, details, editing, deletion reviews and linked activity. [Shared tag changes](business/questions.md#share-a-tag-across-questions) appear on the tag and each affected question. Changes to one question’s own tag list appear on that question.

- The locked .NET Release build, 492 integration tests, 33 tool tests, both EF model checks and migration script exports passed. The [disposable database drill](execution-guide.md#disposable-native-integration) covered fresh and upgraded PostgreSQL databases, the name-only update grant, scoped HTTP access, stale revisions, tag order, linked activity and backup restoration. No schema migration was needed.
- The Docker images built locally. Both [Compose runs](../devops/local/docker/test-compose.py) on ports 8081 and 8082, the isolated restore, 19 operations tests and 13 setup tests passed. The Compose runs checked renaming a restored tag and blocking remote REST access.
- With Node 24.15.0, lint, Canadian English, TypeScript, 133 unit tests and the production build passed. The existing main bundle size warning remains. The [browser scenarios](../apps/web/tests/knowledge-records.spec.ts) cover row actions, filtered returns, linked records and notes, concurrent edits, duplicate names and deletion on a narrow screen. The [captures](frontend/visual.md#chromium-captures) use synthetic records.
- In an initial Firefox run a previous save notice intercepted a click on **Delete** after immediately reopening the task editor. Notifications now appear at the top while editing a record. All 288 cases passed on the final build across Chromium, Firefox and WebKit, including the immediate return to the editor. The suite used a temporary loopback port and local Playwright libraries for WebKit. Repository formatting and documentation checks passed.
- The npm audit and Trivy 0.77.0 source secret scan passed. With the refreshed vulnerability database, Trivy found no high or critical issues in the host image. The PostgreSQL image failed this check with 73 high findings and one critical finding in `libxml2`. The scanner listed no fixed versions for these findings.

The checks used disposable data and simulated providers. They did not exercise a personal installation, a physical phone or tags used by a very large collection.

## Formatted descriptions and answers

Linux x86-64, 19 December 2026, following `43154d0`. The [browser reader](frontend/README.md#read-formatted-descriptions-and-answers) formats existing text locally. [MCP guidance](integrations/mcp.md#write-for-the-browser) describes the choices for new text. No storage, HTTP or MCP input schema changed.

- The [reader tests](../apps/web/tests/formatted-text.test.tsx) check Markdown, pasted lists, labelled fields, automatic links, code, inert HTML, original text with CRLF and oversized input. [JSON tests](../apps/web/tests/embedded-json.test.ts) cover quoted brackets, escapes, duplicate keys, large numbers and invalid data. [Table tests](../apps/web/tests/delimited-text.test.ts) cover CSV and TSV quoting, uncertain prose and size limits.
- The locked npm install, lint, Canadian English, TypeScript, 123 unit tests and production build passed with Node 24.15.0. The reader loads in a separate chunk. The existing main bundle size warning remains. The npm audit and the Trivy 0.77.0 source secret scan passed.
- All 270 browser cases passed across Chromium, Firefox and WebKit. After refining pasted lists, keyboard access and the clipboard fallback, 15 focused cases passed again on the final build. The [synthetic examples](frontend/visual.md#chromium-captures) cover a desktop checklist with a collapsible JSON panel and an event table at 320 px in dark mode. Checks include keyboard control, successful and blocked clipboard access, unchanged editor values, a plain question preview and no embedded image requests. The preview used an alternate loopback port. WebKit used its Playwright binary with libraries extracted into a temporary folder.
- The [MCP transport tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mcp/McpTransportTests.cs) checked initialization, all six create and update descriptions and the original task text passed to a simulated service. The locked Release build, 477 integration and 33 tool tests, [native drill](execution-guide.md#disposable-native-integration) on fresh and upgraded disposable databases, 19 operations and 13 setup tests passed.

No live Google account, installed workspace or external assistant was used. The tests do not establish which format an assistant will choose.

## Links in descriptions and answers

Linux x86-64, 19 December 2026, following `ff6ebfb`. This change affects the web interface only. Task and event descriptions and the full answer in **Questions** now show [web and email addresses as links](frontend/README.md#task-and-event-details). The saved text is unchanged.

- The [component tests](../apps/web/tests/linked-text.test.tsx) check that the displayed text matches the input, sentence punctuation and an unmatched closing bracket stay outside a link, `www.` addresses open over HTTPS, email addresses use `mailto:`, and `javascript:`, `ftp:` and addresses with a user name stay plain text.
- The [record checks](../apps/web/tests/record-details.spec.ts) open a synthetic task with a link in its description and confirm the address and new-tab target. The [question check](../apps/web/tests/web.spec.ts) saves an answer with a link and confirms it in the open answer while the list preview has none. Both passed in Chromium and Firefox. WebKit did not start because this machine lacks its system libraries.
- Lint, Canadian English, type checking, 101 unit tests, the documentation check and the production build passed. The existing main bundle size warning remains. The record, web and editor browser specs passed in Chromium. The rest of the browser suite and WebKit were not run.

## Mail sorting keeps forwarded recruiter requests and shows why mail was not sorted

Linux x86-64, 19 December 2026, following `de188af`. After the installed app moved to `mail_triage_v3`, a test with the sample recruiter email created no task. The installed app ran the new prompt. Its last review counted one message, no record and no failure, which could not tell a message skipped by the filters from one the model ignored, and nothing records the reason. Three paths fit that result: a test sent to one's own address is skipped before OpenAI; a recruiter's text sent from another account has a sender that does not fit the employer, which the identity rule ignored; and a forward puts the request in forwarded text. Which one happened was not determined.

- The [triage prompt](../dotnet/DayByDay.Mail.Business.Message/Sync/MailTriage.cs), now `mail_triage_v4`, counts hiring requests that arrive in a forward. A [hiring request from a sender it cannot confirm](integrations/gmail.md#how-daybyday-sorts-a-message), such as a personal address or a forward, becomes a task titled `Verify, then …` when no other warning sign appears. Its notes ask the owner to confirm the recruiter on the employer's own website first. Every other warning sign, including recruitment scams, still leads to ignore. Filters, the schema and the checks on the model's answer are unchanged.
- **Settings → Mail** now splits the last review into messages skipped by filters and ignored by OpenAI, beside records created and failures, and names what the filters skip. `google/gmail.json` keeps the two counts without message content. The counts from a review before this change show as zero until the next review. The OpenAPI document and web client were regenerated.
- A [triage test](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailTriageTests.cs) sends a synthetic interview request forwarded from a personal address and checks that the forwarded text reaches the model, the new rules and the `Verify, then` task. The [receive test](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailReceiveTests.cs) counts a message from the owner as skipped, a newsletter as ignored and a bill as created, and failures separately. The [settings browser test](../apps/web/tests/mail-settings.spec.ts) checks each count and the filter hint.
- The locked restore and Release build passed without warnings. All 476 integration tests and 33 tool tests passed. Both EF Core models reported no changes. The [native drill](../tests/native.sh) passed for fresh and upgraded installations. Web lint, Canadian English, type checking, 98 unit tests and the production build passed. All 174 browser cases passed in Chromium and Firefox. WebKit still does not start on this host. The operations and setup tests, the documentation check and formatting passed.

The test provider returns a fixed answer, so no model sorted a message with the new prompt. Whether a model writes `Verify, then` tasks for forwarded or personal-address recruiter requests, keeps plain tasks for platform mail and still ignores scams needs a [live check](future/README.md).

## Mail sorting keeps interview and form requests from recruiters

Linux x86-64, 19 December 2026, following `af49ceb`. A recruiter's request to book an interview through a Calendly link, sent with a note about an AI notetaker, was not turned into a task. The [triage prompt](../dotnet/DayByDay.Mail.Business.Message/Sync/MailTriage.cs), now `mail_triage_v3`, adds a [hiring rule](integrations/gmail.md#how-daybyday-sorts-a-message): requests to schedule an interview, pick a time, fill in a form or questionnaire or complete an assessment become tasks, dated the day they arrive when no deadline is given. Merely mentioning AI and links for booking, forms or assessments are no longer warning signs. Hiring platforms and scheduling services count as the employer's own address. Recruitment scams are added to the warning signs, and a task with a form link reminds the owner never to enter passwords, codes or bank or ID numbers. The model now also receives the Reply-To header, where hiring platforms name the recruiter. The other filters, the schema and the checks on the model's answer are unchanged.

- A [triage test](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailTriageTests.cs) sends a synthetic interview request from a no-reply hiring address and checks the Reply-To line, the hiring and security rules and the created task.
- The Release build, all 475 integration tests and 33 tool tests passed. Formatting and the documentation check passed.

The test provider returns a fixed answer, so no model sorted the message with the new prompt. Whether a model now keeps recruiter requests and still ignores recruitment scams needs a [live check](future/README.md) on non-sensitive mail. Messages that Gmail files under **Promotions**, **Social** or **Forums** are still skipped before the model.

## Gmail mailbox tools and settings in backups

Linux x86-64, 19 December 2026, following `52d2eba`. MCP gained [Gmail search, reading, replies, forwards, drafts, labels and mailbox changes](integrations/gmail.md#mcp-permissions) under the new `mail:read` and `mail:write` scopes, with the optional `gmail.modify` Google permission for drafts and mailbox changes. Settings backups moved to [archive version 3](operations/recovery.md#settings-in-a-backup), which adds the mail and OpenAI settings without credentials. Every provider was simulated with synthetic addresses, messages and IDs.

- The backup rules rejected activity that DayByDay itself writes: entries with the source **Gmail** from mail sorting, task and event creations from the browser or local API, and the comparison recorded by a local `mail_send`. Creating a backup after any of these failed with `invalid_backup`. The rules now accept every recorded action and still reject a misplaced comparison. [Archive tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Backup/BackupArchiveTests.cs) cover each source and mail action, settings, malformed settings and version 2 files. [Settings tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Backup/BackupSettingsTests.cs) restore settings through the real Mail and OpenAI features and confirm that tokens and the Platform key stay unchanged.
- [Mailbox tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailboxTests.cs) run each new handler against a fake Gmail: search with a removed message, attachments by part ID, reply all with threading headers and quoting, a forward with the original file, the draft lifecycle, a reply draft, read, star, archive and labels on messages and conversations, Trash and restore, label rules, and the missing management permission. [Compose tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailComposeTests.cs) cover reply addressing and hostile header text. MCP tests cover tool discovery per scope, required details, targets, the upload bound and a denied permission. The Google consent tests cover the optional modify scope.
- The locked restore with NuGet auditing and the Release build passed without warnings. All 474 integration tests and 33 tool tests passed. Both EF Core models reported no changes, so this change has no migration. The OpenAPI document and web client were regenerated.
- The [native drill](../tests/native.sh) passed for fresh and upgraded installations. Its [backup checks](../tests/backup_checks.py) now save a version 3 archive with a changed time zone, keep the current settings when a restore fails, restore them, and return the earlier settings from the safety copy.
- Web lint, Canadian English, type checking, 98 unit tests and the production build passed. All 174 browser cases passed in Chromium and Firefox, including the Gmail management line and the settings shown before a restore. WebKit did not start because this host lacks two system libraries, so it was not tested. The operations and setup tests, the documentation check, formatting and the npm audit passed. Trivy is not installed on this host, so no secret scan ran.

No request reached Gmail. Google's handling of each call, threading in other mail clients, label colours, a grant without `gmail.modify` and a restore on a new installation need a [live check](future/README.md).

## Mail sorting creates tasks from personal requests

Linux x86-64, 18 December 2026, following `821e189`. Only the [triage prompt](../dotnet/DayByDay.Mail.Business.Message/Sync/MailTriage.cs) changed, to version `mail_triage_v2`. A [personal request](integrations/gmail.md#how-daybyday-sorts-a-message) from a real person now becomes a task named after the person and the action. The security rules come first: the model ignores mail that speaks to it or shows signs of phishing or fraud, never copies links, codes or account numbers, and adds a reminder to confirm requests about money or documents with the sender. Filters, the schema and the checks on the model's answer are unchanged.

- The [triage test](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailTriageTests.cs) checks that the request rule and the security rules stay in the instructions sent to OpenAI.
- The Release build, all 417 integration tests and 33 tool tests passed.

The test provider returns fixed answers, so no model was asked to sort a real or synthetic message with the new prompt. How well a model follows these rules, and how often it ignores a genuine request, needs a [live check](future/README.md) on non-sensitive mail.

## OpenAI settings with the ChatGPT plan or a Platform key

Linux x86-64, 18 December 2026, following `06d18bb`. **Settings → ChatGPT** became **Settings → OpenAI**. Its **Connection** switch chooses between the ChatGPT plan and an [OpenAI Platform API key](integrations/openai.md#use-the-openai-platform), and each connection keeps its own model and reasoning level. Both send the same Responses request. The Assistant project, routes, failure codes, installation folder and environment variable now use the OpenAI name. Every provider was simulated with synthetic keys, tokens and models.

- [Connection tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/OpenAi/OpenAiConnectionTests.cs) cover the plan sign-in, a malformed key that never reaches OpenAI, a refused key that is not saved, the filtered Platform list, a reasoning level rejected by the save check, switching in both directions, the key in requests but never in the status, Platform credit errors and removal that keeps the model. [Parsing tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/OpenAi/OpenAiParsingTests.cs) cover the Platform list rules and the failure codes of each connection. [Receive tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailReceiveTests.cs) check that the activity detail names the connection and that a missing key is reported.
- The [ops tests](../devops/local/docker/test_ops.py) cover the `/run/openai` mount and the move of an earlier `chatgpt` folder. The [native drill](../tests/native.sh) passed for fresh and upgraded installations with the new routes.
- The Release build, all 417 integration tests and 33 tool tests passed. The OpenAPI document and web client were regenerated. Web lint, Canadian English, type checking, 98 unit tests, the production build and all 174 browser cases in Chromium and Firefox passed, including both OpenAI panels and the old `#/settings/chatgpt` link. The Trivy secret scan found nothing.

No request reached OpenAI with a Platform key, and the installed app was not updated. The Platform's handling of reasoning levels per model, the permissions a restricted key needs and the error returned when a project budget is reached need a [live check](future/README.md).

## Email attachments through MCP

Linux x86-64, 18 December 2026, following `87a3afa`. `mail_send` and `POST /api/mail/messages` accept up to 10 attachments as UTF-8 text or base64. Sending now uses Gmail's RFC 822 media upload. Gmail's [blocked types](https://support.google.com/mail/answer/6590), [attachment limit](https://support.google.com/mail/answer/6584) and [upload URI](https://developers.google.com/workspace/gmail/api/reference/rest/v1/users.messages/send) were read on the same day.

- [Rule tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailRulesTests.cs) cover inferred types, unsafe names, ambiguous content, invalid base64, blocked extensions, the count and the shared 10 MB bound. [MIME tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailMimeTests.cs) cover the multipart layout, decoded content, RFC 2231 names and line lengths. A [send test](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailSendTests.cs) runs the real handler against a fake Gmail and confirms one upload and an Activity entry with names and sizes but no content. An MCP test confirms that only `mail_send` with `mail:send` exceeds 64 KiB.
- The [native drill](../tests/native.sh) passed for fresh and upgraded installations. On the real host a 100 KB attachment reached the Gmail check through both local REST and MCP, and a blocked extension was rejected.
- The Release build, all 411 integration tests and 33 tool tests passed. The OpenAPI document and web client were regenerated and type checked.

No message with attachments was sent to Gmail. The upload endpoint, Gmail's handling of the encoded names and the time to upload large files need a [live check](future/README.md).

## ChatGPT plan errors and failures in Settings

Linux x86-64, 18 December 2026, following `e8963be`. After the update, a new message failed as `chatgpt_outcome_unknown`. A synthetic request with the stored access token and the selected model returned HTTP 200 without a `Content-Type` header. Its events reported `subscription_sharing_usage_limit_exceeded`. DayByDay had rejected the missing header before reading the events. The token was not printed or renewed, and the request contained no mail. The earlier first failure most likely had the same cause.

- DayByDay now reads a stream without a declared type and reports the plan limit as `chatgpt_quota`. A different declared type still reports `chatgpt_outcome_unknown`.
- **Settings → Mail** shows a problem card with an action and the error code, and lists the last 20 failures with links to Gmail. The state file keeps only message IDs, times and codes.
- The Release build, all 403 integration tests and 33 tool tests passed. The OpenAPI document and web client were regenerated. Web lint, Canadian English, type checking, 96 unit tests, the production build and the six Mail and ChatGPT settings browser cases in Chromium and Firefox passed. Light and dark screenshots of the panel were reviewed with synthetic data. A successful plan response without the header was not observed, because the plan limit was reached.

## Gmail sorting failures and the last review

Linux x86-64, 18 December 2026, following `be75afc`. A first message on an installed app was recorded as reviewed but produced no record, count or error. The code showed two faults: a response over the 45-second ChatGPT limit escaped as a cancellation, and a later read notification replaced the counts. The installed app keeps no logs. The next entry identifies the more likely cause of that first failure.

- Timeouts now report `chatgpt_timeout`. Any other failure on a recorded message is counted as `mail_triage_failed`. Notifications with no new mail, such as reading a message, advance the cursor without replacing the last review.
- [Parsing tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/OpenAi/OpenAiParsingTests.cs) and [receive tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail/MailReceiveTests.cs) cover a stalled response, the caller's cancellation, an unexpected failure and a read-only notification. The Release build, all 402 integration tests and 33 tool tests passed. Web lint, Canadian English, type checking, 93 unit tests, the production build and the Mail settings browser cases in Chromium and Firefox passed. The native drill and other browser cases were not repeated.

## Gmail, ChatGPT sorting and emails sent through MCP

Linux x86-64, 18 December 2026, following `620ee12`. This change affects the API, MCP, web interface, Docker configuration and documentation. Every provider was simulated with synthetic addresses, messages and tokens.

- The locked restore with NuGet auditing and the Release build passed without warnings. All 401 integration tests and 33 tool tests passed. Both EF Core models reported no changes, so this change has no migration. The OpenAPI document and the web client were regenerated.
- The [mail tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Mail) cover validation, MIME headers, body extraction, push verification for the configured subscription, processing each new message once, an expired cursor, watch renewal, failures that are not retried, sorting into a task or event, and filtered or ignored messages. The MCP tests confirm that `mail_send` needs its own scope, records the linked task and reports an unconfirmed send. The [ChatGPT tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/OpenAi) ran a loopback sign-in against a fake provider with PKCE, reuse of the issued client, refresh rotation, a reused token, revocation, catalogue order with fixed reasoning levels, and completed streamed results. The middleware tests confirm that only the connector serves the exact push route and that a `mail:send` key can only send messages. Paging through long Gmail histories and the 30-second time limit were reviewed in code but not tested.
- The [native drill](../tests/native.sh) passed for fresh and upgraded installations. On the disposable host the Gmail and ChatGPT routes reported disconnected, local sends required CSRF, the local listener rejected the push route, and a failed `mail_send` was recorded against its task.
- Web lint, Canadian English, type checking, 93 unit tests and the production build passed. Vite still flags the main JavaScript chunk over 500 kB. All 170 browser cases passed in Chromium and Firefox. WebKit did not start because this host lacks two system libraries, so it was not tested.
- The 18 operations tests, the setup tests and the isolated backup and restore drill passed. The npm audit found no vulnerabilities. A Trivy 0.77.0 secret scan of the source checkout found nothing. The images were not rebuilt or scanned.

Live Google consent with the Gmail permissions, Pub/Sub delivery through the tunnel, a real ChatGPT account, the quality of sorting and the installed Docker app with port 1456 were not tested. See [remaining work](future/README.md).

## Planning actions, edit pages and activity sources

Linux x86-64, 18 December 2026, following `b237dbf`. This change affects the web interface. The [visual review](frontend/visual.md) uses synthetic task, event and interaction data.

- Web lint, Canadian English, type checking, 91 unit tests and the production build passed with Node 24.15.0. Vite still flags the main JavaScript chunk over 500 kB. The dependency audit and a Trivy scan for secrets in the local source checkout passed.
- The [record actions](../apps/web/tests/record-actions.spec.ts) check independent selection, row navigation, a confirmed deletion, the exact occurrence, keyboard tips and return from editing. The [source checks](../apps/web/tests/activity-source.spec.ts) cover notes with a different source from their parent interaction, missing sources and older names.
- All 249 browser cases passed across Chromium 158 with a local executable override, Firefox and WebKit. Google responses were simulated. Real accounts, physical touch devices, screen readers and the installed application were outside this run.

## Task and event details, related activity and workspace width

Linux x86-64, 18 December 2026, following `c782fb5`. The [record checks](../apps/web/tests/record-details.spec.ts) used synthetic data. They cover lookup outside the current period, same-ID tasks in different lists, linked notes, a deleted item, independent retries and returning to a filtered list with the original control focused. The [visual examples](frontend/visual.md) include desktop, tablet and phone layouts.

- Locked Release build, 349 application tests and 33 CLI tests passed. OpenAPI and web types were regenerated. The Security and Knowledge models matched their migrations.
- A disposable PostgreSQL 19 and HTTPS drill passed installation, upgrade, grants and filtered activity checks. The test host blocks Unix sockets, so the drill used temporary loopback authentication. The 18 operations tests and 13 setup tests passed. No installed workspace was changed.
- Web lint, Canadian English, type checking, 79 unit tests and the production build passed. Vite still reports a main JavaScript chunk over 500 kB. All 228 browser cases passed in Chromium, Firefox and WebKit. The [layout checks](../apps/web/tests/workspace-widths.spec.ts) cover widths from 320 to 2560 px.
- Real Google accounts, physical devices and screen readers were outside this run. The browser tests used simulated Google responses.

## Simplified workspace and list navigation

Linux x86-64, 18 December 2026, following `09f8c3e`. Checks used synthetic records and simulated Google responses. The [upgrade path](backend/tools/migration-tool.md#upgrade-and-recovery-guarantees) preserves retired records outside runtime access. Older entries describe their respective releases.

- Locked restore with cached packages and a Release build passed, followed by 341 application and 33 CLI tests. The OpenAPI contract and web types were regenerated. The Security and Knowledge models matched their migrations.
- A disposable PostgreSQL 19 database and HTTPS host passed new installation, repeat migration, earlier schema upgrades, restricted grants, scoped MCP calls, removal of retired routes, activity comparisons, file transfer, backup restoration and rollback. This environment blocks Unix sockets, so the drill used a private loopback connection with temporary SCRAM credentials. Production connection settings were unchanged.
- All 18 operations and 13 setup tests passed. The Docker daemon was unavailable. Compose startup, socket peer authentication, container image scans and an installed upgrade still need verification on a Docker host.
- Web lint, types, Canadian English, 69 unit tests and a production build passed. Vite still warns that the main chunk exceeds 500 kB. All 195 browser cases passed across Chromium, Firefox and WebKit, including the [pagination checks](../apps/web/tests/pagination.spec.ts). A short last page could cause the sticky toolbar to alternate heights. The revised thresholds kept Restore stable.
- Prettier, Ruff, CSharpier, documentation links, npm audit and the Trivy source secret scan passed. The SDK formatter could not connect to its build host through a Unix socket. NuGet vulnerability auditing was disabled for the offline locked restore.

## Completing a scheduled day without creating another task

Linux x86-64, 18 December 2026, following `c34f3a8`. The earlier command could create an independent task for a date already present in Google's schedule. It also reported a stale revision on the final read as an uncertain completion, even before sending a PATCH. The old error did not preserve enough information to identify the cause of an individual failed request.

The [day command tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/GoogleTask/GoogleTaskDayTests.cs) used synthetic provider responses. They covered distinct links, matching list and repeat details, an existing standalone task, missing and ambiguous dates, stale versions, cancellation, overlapping requests, rejected changes and lost responses. An inconclusive PATCH caused one read of the original task and no second write. Only confirmed completion produced a change entry.

- Locked Release build, 355 application tests, 33 CLI tests, all three model checks and the native PostgreSQL and HTTPS drill passed. The exported OpenAPI and regenerated web types were unchanged.
- Both disposable Compose configurations, the isolated restore drill, 18 operations tests and 13 setup tests passed.
- Lint, Canadian English, TypeScript and 70 web unit tests passed. The production build retained the existing warning about the main JavaScript chunk exceeding 500 kB.
- The 189 browser scenarios passed in Chromium, Firefox and WebKit. After the final review hint and direct-link changes, all 42 focused browser cases for [scheduled items](../apps/web/tests/scheduled-items.spec.ts), [occurrences](../apps/web/tests/task-occurrences.spec.ts) and [editors](../apps/web/tests/planning-editors.spec.ts) passed on the rebuilt bundle.
- Formatting, documentation checks, npm audit and the Trivy source secret scan passed. With the local Trivy database, the app image had no high or critical findings. The PostgreSQL image retained 71 high findings and one critical finding.

After a private database export, a normal installation update and `./daybyday doctor` passed. Browser inspection with writes blocked confirmed the new action text, the review hint and matching counts in **Today**, **Next 7 days** and **All future**. During separate owner-authorized cleanup, removing an independent record changed the versions of other tasks without changing their displayed fields or update timestamps. This supports a stale version as a possible explanation for the old failure after an insert. The original provider response remains unknown. Live completion still needs a [disposable account](future/README.md).

## Scheduled dates in Next 7 days and repeating task completion

Linux x86-64, 18 December 2026, following `7be6109`. The [adapter regression tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/GoogleTask/GoogleTaskDayTests.cs) covered different navigation parameters, mismatched paths, ambiguous records and conditional completion. The [web tests](../apps/web/tests/scheduled-items.test.ts) used synthetic occurrences to check date boundaries, separate deadlines, list membership and deduplication. The [browser examples](frontend/visual.md) use intercepted requests.

- Locked Release build, 321 application tests, 33 CLI tests, all three EF model checks and the disposable HTTPS and PostgreSQL drill passed. Both Compose port configurations, the isolated restore drill, 18 operations tests and 13 setup tests passed.
- Lint, Canadian English, TypeScript, 64 web unit tests and the production build passed. All 180 browser cases passed across Chromium, Firefox and WebKit. After adding a scenario for a saved task replacing a preview, all 15 [focused browser cases](../apps/web/tests/scheduled-items.spec.ts) passed. The existing warning about the main JavaScript bundle exceeding 500 kB remains.
- Formatting, documentation checks, npm audit and the source secret scan passed. Trivy with its local database reported no high or critical findings in the app image. The PostgreSQL image retained the earlier 71 high findings and one critical finding.

After a private database export, a normal `./setup.sh` update and `./daybyday doctor` passed. A separate read-only check of the installed workspace confirmed that the **Next 7 days** count matched its rows and the day action was enabled on linked overdue repeats. The browser blocked non-GET requests. No task was created or completed for verification. Live write behaviour still needs a [disposable account](future/README.md).

## Activity comparisons for updates and deletions

Linux x86-64, 18 December 2026. Tests used disposable records and synthetic Google responses. The [viewer examples](frontend/visual.md) show an edited event and a deleted task. No installed data or live provider account was used.

- Release build passed with 313 application and 33 CLI tests. All three EF models matched. The [HTTPS drill](../tests/question_checks.py) verified web, API and MCP changes, suppression of unchanged fields, credential masking and the restriction on reading changed values. [Backup checks](../tests/backup_checks.py) exercised a failed activity insert after a successful delete, archived comparisons, restore and rollback. PostgreSQL 19 ran on a private disposable loopback port with SCRAM because Unix sockets were blocked. A copy of the drill adapted only its database connection and isolation checks. New and upgraded databases passed. Existing activity survived the migration.
- TypeScript, lint, Canadian English, 59 web unit tests and the production build passed. All 168 Playwright cases passed in Chromium, Firefox and WebKit. Following the log warning and backup notice changes, the rebuilt app passed 18 focused browser cases. Vite still reported a main chunk over 500 kB.
- CSharpier, Ruff, Prettier, documentation checks, the source secret scan, 18 operations and 13 setup tests passed. Compose configuration passed for the base app and both connector ports. The environment blocked access to the Docker socket and the SDK formatter build host. Container startup and image scans remain unverified.

## Completing a day after verifying the next task

Linux x86-64, 18 December 2026, following `e409ec8`. The [provider tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/GoogleTask/GoogleTaskDayTests.cs) used synthetic Google responses. They checked creation, readback, conditional completion, simultaneous requests, retry after a stale revision, cancellation, count limits and failed verification. No live account was used.

- Locked restore and Release build passed with 290 application tests and 33 CLI tests. All three EF models matched. The HTTPS checks passed on new and upgraded disposable PostgreSQL 19 databases using password-protected loopback because this test environment blocks Unix sockets. All 18 operations and 13 setup tests passed.
- TypeScript, lint, Canadian English, 54 web unit tests and the production build passed with Node 24.15.0. Vite still reports a main chunk over 500 kB. All 165 browser cases passed across Chromium, Firefox and WebKit. The nine schedule cases passed again after adding the count-limit hint. The npm audit, source secret scan and documentation checks passed.
- Prettier and Ruff passed. The SDK formatter could not open its build host in this environment.

## Shared interface patterns

Linux x86-64, 18 December 2026, following `e1c26fd`. The [interface guide](frontend/interface-guide.md) maps the patterns to DayByDay code. The [visual review](frontend/visual.md) uses an isolated production build, synthetic records and intercepted HTTP responses.

- The locked npm install, lint, Canadian English check, TypeScript, 52 web unit tests and production build passed. Vite still reports a main JavaScript chunk over 500 kB.
- The browser suite passed 162 cases across Chromium, Firefox and WebKit. The checks include keyboard selection, first use, help, settings, mobile pagination, routine failures, combined event filters and completing one occurrence. After correcting a transient overflow at 320 px, the nine-width navigation and list test passed five additional times in WebKit.
- Locked .NET restore and Release build passed with 241 application and 33 CLI tests. All three EF models matched their migrations. Regenerating OpenAPI and the TypeScript client produced no contract changes. The 18 operations and 13 setup tests passed.
- Formatting, document links and Git whitespace checks passed. The npm audit found no vulnerabilities and the Trivy source secret scan passed.

The review excluded installed data, live provider access, physical devices and screen readers. No deployment, image rebuild or change to the database was part of this interface update.

## Scheduled occurrences and single-record completion

Linux x86-64, 18 December 2026, following `18e9792`. The tests used disposable records, simulated Google responses and intercepted browser traffic. The [schedule reader](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/GoogleTask/GoogleTaskOccurrencesTests.cs) checks date boundaries, recurrence descriptions, pagination, read-only IDs and failure handling. The [connection tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/GoogleConnectionTests.cs) check separate credentials, restricted scopes, verified identity and disconnection.

- Locked restore and Release build passed with 241 application tests and 33 CLI tests. The three EF Core models have no pending changes. OpenAPI and TypeScript contracts were regenerated.
- The disposable Linux HTTPS and PostgreSQL drill passed before and after the upgrade, including scope and CSRF checks, required completion fields, backups and activity. All 18 operations and 13 setup tests passed. Disposable Compose projects passed on connector ports 8081 and 8082 using separate local image tags. Neither drill enabled a public tunnel.
- Lint, Canadian English, TypeScript, 44 web unit tests and the production build passed. The main JavaScript chunk still exceeds the Vite size threshold. All 144 [browser scenarios](frontend/visual.md) passed across Chromium, Firefox and WebKit. They include two dates with the same title, a read-only unmatched task, stale writes and reopening a single occurrence.
- Formatting, document links, npm audit and the source secret scan passed. Trivy reported no high or critical findings in the host image. The PostgreSQL image retained the previously recorded 71 high findings and one critical finding in `libxml2`.

No live OAuth consent, provider writes or installed instance were used. A [live rehearsal](future/README.md) is still needed to verify the dates and task links Google returns, series exceptions and the time at which the next task appears.

## Future tasks and completed matches

Linux x86-64, 18 December 2026, following `65def54`. The [task filters](../apps/web/tests/outlook.test.ts) and [browser scenarios](../apps/web/tests/outlook.spec.ts) used synthetic records. They covered the seven-day boundary, dates in another year, deadlines without scheduled dates, opening a task and returning to the future list, and finding a completed match without a write.

- Lint, Canadian English, TypeScript, 41 web unit tests and the production build passed. The existing main bundle size warning remains. The full browser suite passed 129 cases in Chromium, Firefox and WebKit. All 18 dashboard cases passed again after the deadline action and empty search adjustments. The [screenshots](frontend/visual.md) use intercepted responses.
- All 14 Google Tasks adapter tests passed using the existing Release build. The npm audit, source secret scan, changed-file formatting and documentation checks passed.

The browser tests do not establish when Google will return another occurrence of a repeating task. See [provider limits](integrations/google-calendar.md#find-a-missing-repeat).

## Planning dashboard, action links and bulk changes

Linux x86-64, 18 December 2026, following `87318c9`. The automated checks used synthetic data.

- Locked restore and Release build passed. All 196 application tests and 33 CLI tests passed. The [Calendar tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Calendar) cover recurrence, time zones, reminders and protecting instance edits. The [Tasks tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/GoogleTask) cover deadlines, links, parent selection and preserving existing scheduled times. The OpenAPI schema and TypeScript types were regenerated.
- Lint, Canadian English, TypeScript and production build checks passed. The existing Vite warning about the main bundle exceeding 500 kB remains. All 40 web unit tests and 123 Playwright cases passed across Chromium, Firefox and WebKit. [Synthetic screenshots](frontend/visual.md) show the dashboard, agenda, task selection and editors. The browser tests intercepted provider requests and included Back, Forward, reload, cancellation, stale revisions and partial results.
- The three EF model and migration script checks, the native disposable HTTP drill, both Compose configurations, 18 operations tests and 13 launcher tests passed. Formatting, document links, npm audit and the source secret scan passed. With its local vulnerability database, Trivy reported no high or critical findings in the application image. The PostgreSQL image retained 71 high findings and one critical finding in libxml2, with no fixed versions reported.
- After a private database export, a normal `./setup.sh` update preserved the installation. `./daybyday doctor` passed. The installed bundle contained the dashboard and routes. The local schema contained series, recurrence settings, deadlines and parent IDs. The HTTPS listener remained on loopback. PostgreSQL and the Docker tunnel reported healthy. The anonymous public MCP POST returned the expected 401 challenge using public DNS. The system resolver still failed to resolve the public hostname.

No live Google writes or authenticated external MCP calls were used for verification. See [remaining checks](future/README.md).

## Database backups in Settings

Linux x86-64, 18 December 2026, following `119c1be`. Tests used disposable data.

- Locked .NET Release restore and build passed with 182 application and 33 integration CLI tests. The [archive and storage tests](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Backup) cover the size limit, checksums, malformed data, relationship checks, private files, cancellation and concurrent access. All three EF model checks and migration script exports passed. OpenAPI and the web client types were regenerated.
- The [HTTP drill](../tests/backup_checks.py) passed on a fresh database and after a two-schema upgrade. It checked download, upload above the host's normal 64 KiB limit, byte preservation, required confirmation, restored answers and tag order, paused schedules and rollback from a safety copy. Withholding the activity insert permission forced a failure late in the transaction. The original records remained intact.
- Both [Compose drills](../devops/local/docker/test-compose.py) verified backup persistence across restart, restored runs and questions, and denial through the tunnel. The [isolated CLI restore](../devops/local/docker/test_restore.py), 18 operations tests and 13 launcher tests passed.
- Web lint, type, locale and production builds passed with 23 unit tests and 75 browser cases across Chromium, Firefox and WebKit. The [Settings screenshots](frontend/visual.md) use synthetic data. Browser tests used intercepted API responses. The existing main bundle size warning remains.
- Repository formatting, documentation links, npm audit and the local source secret scan passed. Trivy reported no high or critical findings for the application image. PostgreSQL retained the previous 71 high findings and one critical finding with no fixed versions listed.

After a private CLI export and a normal `./setup.sh` update, `./daybyday doctor` passed. The local web bundle, backup list and OpenAPI endpoints returned 200. The private storage directory passed its permission check. PostgreSQL and the Docker connector were healthy. With public DNS the tunnel returned 403 for `GET /api/backups` and the expected DayByDay 401 challenge for the anonymous MCP root POST. No Settings restore ran against the installed database.

## Public MCP hostname with an empty Path

Linux x86-64, 18 December 2026, following `f07588a`. The Docker connector received one published route for the configured hostname, with an empty Path and the expected private origin. The running application already handled `POST /`. No container restart was required.

- `./daybyday doctor` passed. The system resolver still failed to resolve the public hostname during `./daybyday tunnel check`. The optional [public DNS check](integrations/cloudflare-tunnel.md#check-dns-separately) passed with curl 8.18.0 and verified HTTPS.
- Both public IPv4 addresses returned HTTP 401 with the DayByDay Bearer challenge on anonymous `POST /` and `POST /api/mcp`. Browser GET requests to `/`, `/api/questions` and `/api/mcp-access` returned 403. No active key was sent. [Authenticated external client checks](future/README.md) remain separate.
- All 16 operations tests and 13 setup tests passed. Tests cover the opt-in DNS flag, anonymous POST target, rejection of redirects and unexpected challenges, and missing curl. The .NET Release build and 200 tests passed. The [native and Compose drills](execution-guide.md#disposable-native-integration) passed with synthetic credentials and disposable data, including both supported private ports in separate Compose projects.

## Tag suggestions, CQRS folders and the MCP hostname

Linux x86-64, 18 December 2026. The previous release is `0729a8c`.

- Locked .NET Release build, 167 application tests, 33 integration CLI tests and all three EF model checks passed. The [architecture test](../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/ArchitectureTests.cs) checks the source files in `Commands` and `Queries` against registered request and handler pairs. It identified four misplaced files before the move.
- The [native drill](../tests/native.sh) passed for fresh and upgraded installations, including the conversion of 208 synthetic questions. The 28 launcher and operations tests passed. The [Compose drill](../devops/local/docker/test-compose.py) tested both private ports separately. An authorized disposable MCP client could use either root or `/api/mcp`. The connector rejected browser and REST traffic.
- The web build, lint, type and locale checks, 21 unit tests and 69 browser cases passed across Chromium, Firefox and WebKit. [Synthetic views](frontend/visual.md) cover tag suggestions, keyboard controls and narrow layouts. The desktop shortcut opens a filtered question list from the workspace search. The main web bundle still produces a size warning.
- npm audit and the local source secret check passed. The local Trivy database reported no high or critical findings for the application image. PostgreSQL retained 71 high findings and one critical finding in `libxml2`. The scanner listed no fixed versions.

Twelve focused browser cases passed again after shortening the mobile placeholder and adjusting the directory input limit. These checks included touch emulation. Physical phones and screen readers were not tested.

After a private backup and `./setup.sh` update, `./daybyday doctor` passed. The local interface and both question collection routes returned 200. Settings reported the bare hostname. Only the local HTTPS port was published and the Docker connector was healthy.

The system resolver could not resolve the public hostname during `./daybyday tunnel check`. With [public DNS and verified TLS](integrations/cloudflare-tunnel.md#check-dns-separately), both addresses returned 404 for `POST /` and the expected DayByDay 401 Bearer challenge for `POST /api/mcp`. Neither exposed the local interface or the tested REST endpoints. At that time the tunnel path filter matched `/api/mcp`. The [subsequent check with an empty Path](#public-mcp-hostname-with-an-empty-path) supersedes this result. No personal key was sent during these checks.

## Shared tag entities

Linux x86-64, 18 December 2026. The previous Questions release is `92c1e8b`.

- Locked Release build, 157 application tests and 33 integration CLI tests passed. All three EF snapshots matched their models and all three review scripts were generated.
- The [native drill](../tests/native.sh) exercised fresh, repeat and two-schema installation. The [tag upgrade](backend/tools/migration-tool.md#convert-existing-question-tags) converted 208 synthetic questions in two batches. Reconstructing the prior representation from 209 links and three shared tags matched the originals, including order, revisions and an untagged question.
- [HTTP tests](../tests/question_checks.py) covered two concurrent creates using the same normalized name, reordering, removing one question’s links, counting the remaining references and deleting the last reference. The REST and MCP contracts did not change.
- Both disposable Compose port configurations, isolated export and restore, 28 launcher and operations tests and repository formatting checks passed. Trivy reported no source secrets or high or critical application image findings. The PostgreSQL findings remained unchanged from the earlier release.

## Tagged questions and answers

Linux x86-64, 18 December 2026. The previous release is `0fbe8a7`. Tests used disposable records and machine credentials.

- Locked .NET Release restore and build passed with 156 application tests and 33 integration CLI tests. All three EF model checks and idempotent migration script exports passed.
- The [native drill](../tests/native.sh) verified REST and MCP create, search, answer and delete operations, exact tags, counts, accented text, literal wildcards, stale revisions, source and activity details. It repeated the checks after upgrading a two-schema export and verified that existing activity survived. The isolated backup and restore drill passed.
- The [Compose drill](../devops/local/docker/test-compose.py) passed with each supported connector port. A question created through the browser API was available to a scoped MCP client by tag and survived restart. The private connector rejected the REST endpoints. The operations and setup suites passed 28 tests.
- The web build, type, lint and locale checks passed, along with 19 unit tests and 60 browser cases. [Synthetic views](frontend/visual.md) cover desktop and phone layouts. The bundle size warning remains for the main web entry. Questions loads separately.
- npm audit and the source secret scan passed. Local Trivy image checks reported no high or critical findings for the host. PostgreSQL retained the same 71 high findings and one critical finding as the previous release. The local scanner database listed no fixes for them.

After a private backup and a normal `./setup.sh` update, `./daybyday doctor` passed. Chrome opened the editor and both knowledge scopes were off with no key installed. Both local collection endpoints returned 200. The application remained bound to `127.0.0.1:7443` with a healthy PostgreSQL container and a single healthy Docker connector. The host resolver could not resolve the public name. Using [public DNS and TLS](integrations/cloudflare-tunnel.md#check-dns-separately), both returned addresses challenged an anonymous MCP POST with 401 and rejected the root and both REST collections with 403.

The [MCP instructions](integrations/mcp.md#use-answers-to-make-decisions) and tool discovery were tested with synthetic clients. An independent assistant's decision process was not tested.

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

## Server-side filters and page totals

Checks on Linux x86-64, 20 December 2026, with synthetic data only. This covers `GET /api/questions`, `GET /api/questions/tags`, `GET /api/activity`, `GET /api/backups` and the MCP tools that return the same pages.

| Boundary    | Evidence                                                                                                                                                                                                                                                                                                                                                                                                              |
| ----------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Backend     | Release build with no warnings (restored from the existing locks). 582 integration tests (1 skipped) and 33 CLI tests passed. New cases cover the question and tag order, the unfiltered count query, rejected orders and the backup total with an offset past the end. The OpenAPI document and generated web types were regenerated.                                                                                |
| Native HTTP | [Native drill](../tests/native.sh) passed on an isolated PostgreSQL socket. It checked `total` and `hasMore` for questions, tags and activity, an offset past the end, `sort=name`, `sort=unanswered` and `sort=count`, rejected orders and date ranges (422), the case-insensitive `DayByDay-Search` header with literal `%`, its 422 over 100 characters, and the activity upgrade checks after the new page shape. |
| Web         | Lint, types, locale check, build, 184 unit tests and 152 Playwright cases passed on Chromium and on Firefox. WebKit could not start on this machine because a system library (`libavif.so.16`) is missing, so it was not run.                                                                                                                                                                                         |

The previous contract returned a bare activity array and pages without `total`. The old `2+` page status and the page-only sorting, counts and activity search no longer exist. The Today question numbers (**Updated today**, **Last 7 days** and the daily bars) now come from one server count per day and one for the week, with no `100+` cap. These checks did not measure the cost of the count query on a large collection.

## Deployment and external checks

- A separate backup of the earlier database was verified before recreation. Setup preserved the earlier volume and configuration. The updated release passed a subsequent normal update. The app publishes only `127.0.0.1:7443`. PostgreSQL and the single Docker connector were healthy, with the Linux connector service inactive and disabled. No Google grant or MCP key was installed.
- An isolated Chrome session opened Today directly on the installed build, the Google file picker, MCP settings with local and remote endpoints and no key, and Activity. No personal records, keys or callbacks were used.
- Both supported private port choices passed the synthetic Compose drill. For the existing public route, a TLS check with [public DNS](integrations/cloudflare-tunnel.md#check-dns-separately) received the expected 401 Bearer challenge for the MCP POST and 403 for the root, activity API and MCP management. The host's normal resolver returned name not found. The external check used no credentials.
- The source secret scan passed. After updating account packages and removing unused binaries, Trivy found no high or critical entries in the application image. The PostgreSQL image retained 71 high and one critical package finding without published fixes in the scanner database. The critical item concerns [libxml2 in Debian](https://security-tracker.debian.org/tracker/CVE-2026-6653). These are package findings. Exploitability in DayByDay was not assessed. PostgreSQL has no network listener. Track distribution updates and repeat the [scan](quality/local-verification.md#local-security-checks).

An authenticated external client, live Google consent, macOS, large histories and assistive technology require [separate verification](future/README.md). See [reproduction steps](quality/local-verification.md).
