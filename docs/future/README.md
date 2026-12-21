# Remaining work

See the [verification record](../verification.md) before claiming these checks.

## Progress log

This section is the handoff for whoever continues the work, human or agent. Update it in the same change as the work it describes. Record what was observed, the files that own the change and the commands that prove it. Keep unfinished and unverifiable items in the lists below.

Baseline, 21 December 2026, at `aa3faf4` with a clean tree: the locked Release build had no warnings, 714 integration tests and 33 tool tests passed, and one test was skipped (the native HTTPS fixture, which runs through `tests/native.sh`).

Triage of this document:

- **Needs a live account, a device or another network.** The first block of bullets below (browser alerts, inline edits on a phone, public activation, Google rehearsals, an external MCP client, Docker Desktop on macOS, Gmail, ChatGPT, OpenAI Platform, restore of a version 3 backup on a fresh installation, attachments through a real assistant) cannot be run from a development checkout. They stay open. An agent can only prepare the local part and record what it observed.
- **Built and verified locally, 21 December 2026.** The measurements on a large collection, the stored search columns, the change-log deadline and the 50,000-task limit; repeat rules and reminders in the web task editor; guests in the web event editor; task list management in REST, MCP and the web app; and the 180-day limit on planning history. Each has a "Done" entry below.
- **Built and verified locally, 21 December 2026 (Stage 2).** Optional two-way Google sync with a persistent queue, retries, conflict choices, description truncation flags, a restore rebuild, REST, MCP and web controls. It has only run against an in-memory Google: see [Done: Stage 2](#done-stage-2-optional-google-sync) and the live checks below.
- **Built and verified locally, 21 December 2026 (Stage 3, OAuth half).** The OAuth server for MCP clients, with a request context, a connections page and an audit log. See [Done: Stage 3](#done-stage-3-oauth-server-for-mcp-clients).
- **Built and verified locally, 21 December 2026 (Stage 3, multi-user phase 1).** Users, per-request user, Knowledge and activity isolation, owner-only gate, People settings. Sign-up is open by default (`DAY_SIGNUP=0` closes it). See [Done: Stage 3 multi-user phase 1](#done-stage-3-multi-user-phase-1).
- **Built and verified locally, 21 December 2026 (Stage 3, multi-user phase 2).** Per-member Google grants (encrypted), sync, Gmail, OpenAI key and backups, with erasers. Only fakes were used. See [Done: Stage 3 multi-user phase 2](#done-stage-3-multi-user-phase-2).
- **Built and verified locally, 21 December 2026 (Stage 3, multi-user phase 3).** A privacy statement, bounded open sign-up (member cap, hourly cap), per-member storage caps and self-service account removal. See [Done: Stage 3 multi-user phase 3](#done-stage-3-multi-user-phase-3).
- **Everything that is still open, in one place:** the [review list](#review-list-limits-and-items-to-revisit).

Completed work and decisions are listed here as they land.

### Done: measurements on a large collection, search columns, the change feed and the task limit

21 December 2026. Observed on Linux with PostgreSQL 19 from `.tools/postgres` on a private socket, synthetic data only.

- **How to repeat it.** [ScaleMeasurementTests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Scale/ScaleMeasurementTests.cs) stays skipped unless `DAY_MEASURE_SCALE=1`. It seeds 100,000 questions with two tags each (one tag on a third of them), 200,000 activity entries and 20,000 tasks, runs `ANALYZE` and times each query twice. The second run is reported. Command: `DAY_MEASURE_SCALE=1 dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build --filter FullyQualifiedName~ScaleMeasurementTests --logger "console;verbosity=detailed"`. `DAY_SCALE_QUESTIONS`, `DAY_SCALE_ACTIVITY` and `DAY_SCALE_TASKS` change the sizes.
- **Counts and pages were never slow.** At 100,000 questions a page with its exact total took 3–120 ms (newest 9 ms, last page 42 ms, unanswered 7 ms, tag on a third of the rows 86 ms, literal search for `100%_done` 119 ms, ordinary word 53 ms). Tag lists with counts took 22–62 ms and 200,000 activity entries took 8–177 ms for a page with its total, including the `DayByDay-Search` text match (166 ms). The count queries therefore need no extra index and no `1000+` cap.
- **One query was slow, and is fixed.** Searching ignoring accents translated every row with `translate()`: 4,464 ms for `reuniao` and 2,566 ms with no match at 100,000 questions, and 394 ms for tasks at 20,000. The Knowledge and Planning models now map stored generated columns that hold the folded text (`question_folded`, `answer_folded`, `title_folded`, `description_folded`), added by the two `FoldedSearchColumns` migrations. The same searches now take 59 ms, 58 ms and 18 ms. The table of letters lives once in [AccentFold](../../dotnet/DayByDay.Common.EntityFramework.Core/Text/AccentFold.cs). A change to it needs a new migration. No code writes the columns, so the grants, backups and restores are unchanged, and an older backup restores into the new schema. The database fills them for existing rows when the migration runs.
- **Tag review, rename and delete.** Reviewing a tag linked to 33,334 questions took 31 ms. Renaming it took 2.3 s and 527 MiB of allocations (peak working set of the whole test process 253 MiB) and wrote 33,335 activity entries. Deleting a tag linked to 10,000 questions took 1.2 s and 247 MiB. The change log had a fixed 5 s deadline for the whole write, which a slower disk could pass for a tag on a few tens of thousands of questions, leaving a partial history and the `DayByDay-Activity: unconfirmed` header. [ChangeLog.Deadline](../../dotnet/DayByDay.Security.Business.Session/Activity/Service/ChangeLog.cs) now adds one second for every 5,000 targets, up to two minutes ([tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Activity/ChangeLogDeadlineTests.cs)).
- **Batch and feed.** A batch of 100 task updates through `tasks_batch_update` took 200 ms and 14 MiB. The change feed over those 100 updates took 2 ms. [ChangeFeedDatabaseTests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Overview/ChangeFeedDatabaseTests.cs) edits, completes, deletes and creates tasks and events (an update through the MCP patch service included) on a real database and checks that `changes_since` reports each once with the right kind. [QuestionSearchDatabaseTests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Question/QuestionSearchDatabaseTests.cs) searches accented questions on a real database in both directions and after an edit.
- **A defect found and fixed.** `GET /api/planning/google-tasks` answered `invalid_page` once a user had more than 5,000 tasks, so the web app could no longer load its lists, and `changes_since` failed the same way when more than 5,000 tasks changed after its cursor, for example after a large import. The Google import adapter stopped at the same size. All three limits are now 50,000 tasks (the adapter reads up to 500 pages of 100 for one list), and [LargeTaskListTests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Planning/LargeTaskListTests.cs) loads 5,200 tasks through the list and the feed.

### Done: repeat rules and reminders in the web task editor

21 December 2026.

- **Contract.** `PUT /api/planning/google-tasks/{id}` accepts `recurrence` (an `RRULE:` string, `none` to stop repeating, absent to keep the rule) next to `reminders`. [GoogleTaskUpdateRequestDto](../../dotnet/DayByDay.Models.Planning/Dtos/GoogleTask/GoogleTaskUpdateRequestDto.cs) carries it into `TaskEdit.From`. The rules are the ones `TaskRules` already applied through MCP: a repeating task needs a scheduled date, no deadline and no parent. [OpenAPI](../backend/openapi.json) and `apps/web/src/platform/openapi.ts` were regenerated.
- **Web.** The Detailed task editor has a **Repeat and reminders** section ([task-options.tsx](../../apps/web/src/domains/planning/task-options.tsx), [task-repeat.ts](../../apps/web/src/domains/planning/task-repeat.ts)): daily, weekly with days, monthly by date or by weekday, yearly, an interval, an end by date or count, and up to ten reminders at a date and time in the display zone. The editor sends `recurrence` and `reminders` only when they changed. Task details list both.
- **Reminder alerts.** An open tab announces a reminder when it falls due ([task-reminders.ts](../../apps/web/src/domains/planning/task-reminders.ts), [use-task-reminders.ts](../../apps/web/src/domains/planning/use-task-reminders.ts)): a toast, and a generic browser alert ("A task reminder is due.") when the owner has allowed browser alerts. A reminder counts as seen once announced (kept in `localStorage` as `dbd.reminders.seen`), and one that fell due more than 12 hours before the tab opened is not announced. Nothing reaches a closed browser. That needs the Stage 2 worker or a push service.
- **Proof.** `AFullUpdateSetsKeepsAndStopsTheRepeatRuleAndTheReminders` in `LocalTasksTests`; vitest `task-repeat.test.ts` (10) and `task-reminders.test.ts` (5); Playwright `task-repeat.spec.ts` (4 scenarios, with the display zone pinned to UTC because Chromium and Node disagree on December 2026 in `America/Vancouver`).

### Done: guests in the web event editor

21 December 2026. The Detailed event editor has a **Guests** field (one address per line or separated by commas, up to 200). [calendar.ts](../../apps/web/src/domains/planning/calendar.ts) sends `attendees` only when the list changed and keeps the name, answer and optional flag of guests who stay. A guest is stored with the event and **never emailed**: sending invitations belongs to the Stage 2 sync. A bad address blocks the save and appears in the required-fields list once something is typed. Proof: vitest `event-guests.test.ts` (8) and Playwright `event-guests.spec.ts`.

### Done: task list management

21 December 2026.

- **Backend.** `POST`, `PUT` and `DELETE /api/planning/task-lists` create, rename and delete a list ([TaskListsController](../../dotnet/DayByDay.Planning.Business.TaskItem/Controllers/TaskListsController.cs), [TaskLists.cs](../../dotnet/DayByDay.Planning.Business.TaskItem/Persistence/TaskLists.cs)). Names are 1 to 200 characters and unique ignoring case, with at most 100 lists. A list that has tasks is deleted only with `moveTo` (every task and subtask moves in order) or `deleteTasks=true` (tasks are deleted with their history kept); sending neither answers 409 `task_list_not_empty` with `details.taskCount`. A list holding a read-only imported task answers 422 `google_task_read_only`. The write results are an ID or a bool, as the architecture tests require.
- **MCP.** `task_list_create`, `task_list_rename` and `task_list_delete` need `planning:write`. The tool count is now 61 and the write tools 21. `TASK_LIST_NOT_EMPTY` is a new error code, and `changes_since` reports a created list as a created entry.
- **Web.** **Task lists** in Calendar opens a dialog to create, rename and delete lists, with a move-or-delete choice for a list that has tasks.
- **Decision: calendars are not managed.** Every event lives in the primary calendar and no event contract names a calendar. Managing calendars needs a `calendarId` on events, on every event route and tool, and a picker in the editor and Calendar. It only matters once events can sync to Google, so it moves to Stage 2.
- **Proof.** `LocalTaskListsTests` (8), `McpPlannerTests` (list create, rename, delete, a read-only key), updated MCP discovery counts, Playwright `task-lists.spec.ts` (2) and a demo-mode unit test.

### Done: Stage 3 OAuth server for MCP clients

21 December 2026. User guide: [Sign in assistants with OAuth](../integrations/oauth.md). Built as the first half of Stage 3, still for one owner.

- **Server.** [The OAuth feature](../../dotnet/DayByDay.Security.Business.Session/OAuth) serves RFC 9728 and RFC 8414 metadata, RFC 7591 registration of public clients, authorization code with S256 PKCE, RFC 8707 audience checks, single-use 60-second codes, 15-minute access tokens, 30-day refresh tokens that rotate with replay detection, RFC 7009 revocation, RFC 9207 `iss` and the RFC 6749 error shape. Codes and tokens are stored as SHA-256 hashes. The approval screen is part of **Settings → MCP access**.
- **Request context.** The MCP route resolves every call to an [McpPrincipal](../../dotnet/DayByDay.Api.Mcp/McpPrincipal.cs) (user ID, authentication method, client ID, scopes), for the static key and for a token. Challenges carry `resource_metadata`.
- **Controls.** The owner lists and disconnects connections and reads a 100-event audit log. `DAY_OAUTH=0` closes the routes and `DAY_MCP_STATIC_KEY=0` switches the static key off.
- **Database.** Migration `OAuthServer` (Security) with six tables and column-level grants checked by `tests/native.sh`. Nothing is archived, so there is no backup version change.
- **Decided with the owner.** Do OAuth first, keep the screens in Canadian English, and open multi-user sign-in to any Google account when that work starts.
- **Proof.** `OAuthTests` (13), `OAuthHostTests` (6), the existing MCP, browser access and OpenAPI tests, the web `mcp-oauth` Playwright tests, and the OpenAPI drift check. Results are in the [verification record](../verification.md).

### Done: Stage 3 multi-user phase 3

21 December 2026. User guides: [People and member accounts](../security/multi-user.md#limits-for-open-sign-up) and the [privacy statement](../security/privacy.md). Decided with the owner: finish phase 3 in full, keep sign-up **open by default** and bound it, then record every limit and open question in the [review list](#review-list-limits-and-items-to-revisit).

- **Sign-up limits.** `DAY_MAX_MEMBERS` (25) and `DAY_SIGNUPS_PER_HOUR` (10) are checked in [UserDirectory](../../dotnet/DayByDay.Security.Business.Session/Users/UserDirectory.cs) in a transaction under an advisory lock. A refusal is `signup_full` (403) or `signup_limited` (429), and the Google callback sends the browser to `/?google=full` or `/?google=limited`, which the sign-in page explains and then clears from the address. Existing members are never refused. `DAY_SIGNUP=0` still closes sign-up.
- **Per-member storage caps.** [MemberLimits](../../dotnet/DayByDay.Security.Common.Domain/MemberLimits.cs): `DAY_MEMBER_QUESTIONS` (10,000), `DAY_MEMBER_TASKS` (20,000), `DAY_MEMBER_EVENTS` (20,000) and `DAY_MEMBER_BACKUPS` (10), refused with `question_limit`, `task_limit`, `event_limit` and `backup_limit` (409). 0 means no limit, a typo keeps the default and the owner is never limited. No migration was needed: the checks count existing rows.
- **Account removal.** `POST /api/account/removal` lets a member delete their own account after typing their email. It reuses the owner's removal and its per-module erasers ([AccountController](../../dotnet/DayByDay.Security.Business.Session/Users/Controllers/AccountController.cs), [RemoveAccountCommandHandler](../../dotnet/DayByDay.Security.Business.Session/Users/Commands/RemoveAccount/RemoveAccountCommandHandler.cs)).
- **Privacy statement.** [privacy.md](../security/privacy.md) is the source. The text is in [privacy.tsx](../../apps/web/src/domains/settings/privacy.tsx), shown at `#/privacy` before sign-in and in **Settings → Privacy** for the owner and members. People shows member places used and the hourly limit.
- **Decision: sign-up stays open by default.** The limits above are the answer to the abuse question. The alternatives (closed by default with an invitation list, or an email allow-list) were not built and are in the review list.
- **Proof.** `MemberLimitsTests` (5), `UserTests` (member cap, hourly window, self-removal, route gate), `BackupStorageTests` (member archive cap), the web `users`, `sign-in` and `settings-layout` Playwright tests, `google.test.ts`, and the OpenAPI drift check. Results are in the [verification record](../verification.md).

### Done: Stage 3 multi-user phase 2

21 December 2026. User guide: [People and member accounts](../security/multi-user.md). Decided with the owner: finish phase 2 in full. Everything ran against fakes and a disposable database, never a real second Google account or OpenAI key.

- **Google per member.** Table `security.google_grants` (migration `GoogleGrants`, column-level grants checked by `tests/native.sh`) holds one AES-256-GCM payload for each user, with the user ID as associated data and the key in `user-grants.key` under `DAY_HOME/google`. A member connects with the owner's client and must use the account they signed in with. Tokens come from [MemberCalendarCredentials](../../dotnet/DayByDay.Api.Host/Configuration/MemberCalendarCredentials.cs), and the scoped [UserCalendarCredentials](../../dotnet/DayByDay.Api.Host/Configuration/UserCalendarCredentials.cs) and [UserMailCredentials](../../dotnet/DayByDay.Api.Host/Configuration/UserMailCredentials.cs) choose the owner's or the member's.
- **Sync.** The worker runs the owner and then each member with a grant, each acting as that user ([ActingUser](../../dotnet/DayByDay.Security.Business.Session/Users/ActingUser.cs)) with its own failure handling.
- **Gmail.** Mail state is a private folder for each member. Pub/Sub details stay the owner's and serve every mailbox. A push notice is verified once, mapped to a user by the mailbox address and synced in a scope that acts as that user ([MailPushSync](../../dotnet/DayByDay.Mail.Business.Message/Sync/MailPushSync.cs), [MailMailboxes](../../dotnet/DayByDay.Mail.Business.Message/Sync/MailMailboxes.cs)). A member's assistant can hold Mail permissions for their own mailbox.
- **OpenAI.** A member keeps an API key and model choice in a private folder. ChatGPT sign-in stays the owner's (`owner_only`).
- **Backups.** Each user has an archive folder, and members get the Backups tab.
- **Erasers.** Mail, OpenAI, backups and the member's Google grant are removed with the member.
- **Missing connection.** Instead of a single `PROVIDER_NOT_CONNECTED` code the existing codes stay: `google_reconnect`, `gmail_disconnected` and `openai_key_required`.
- **Proof.** `MemberGoogleTests` (5), `UserTests`, `SyncWorkerTests`, `MailReceiveTests` (a member's push), `OpenAiConnectionTests` (a member's key), `BackupStorageTests`, `OAuthTests`, `tests/native.sh` and the web `users` Playwright tests. Results are in the [verification record](../verification.md).

### Done: Stage 3 multi-user phase 1

21 December 2026. User guide: [People and member accounts](../security/multi-user.md). Decided with the owner: build in three safe phases, open sign-up by default, with Mail, OpenAI and backups owner-only.

- **Identity.** `security.users` (migration `Users`), [UserDirectory](../../dotnet/DayByDay.Security.Business.Session/Users/UserDirectory.cs), sessions that carry a user ID, [RequestUser](../../dotnet/DayByDay.Security.Business.Session/Users/RequestUser.cs) as the per-request `ICurrentUser`, the MCP principal acting as its user, and `DAY_SIGNUP` (on by default).
- **Isolation.** `user_id` on Knowledge and activity (migrations `UserScope` and `ActivityScope`, backfilled with the owner's ID) and global query filters that fail closed. Tag names are unique per user.
- **Gate.** [MemberAllows](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs) lists what a member may use. Everything else answers `403 owner_only`. A member cannot approve Mail permissions for an assistant.
- **People.** Owner list, disable, enable and remove with per-module erasers. Per-user rate-limit partitions for the web quota.
- **Backups.** Cover the signed-in user's rows only. The archive format is unchanged.
- **Proof.** `UserTests` (members, sign-up, disable, remove, isolation, the route gate), `OAuthTests`, `tests/native.sh` (grants, upgrade) and the web `users` Playwright tests. Results are in the [verification record](../verification.md).

### Done: Stage 2 optional Google sync

21 December 2026. On by default, off with `DAY_SYNC=0` (also `DAY_SYNC_WEBHOOK`, `DAY_SYNC_POLL_MINUTES`; Compose passes all three through). The user-facing rules are in [two-way sync](../integrations/google-calendar.md#two-way-sync) and the design in the [architecture guide](../architecture/README.md).

- **Engine.** [SyncEngine](../../dotnet/DayByDay.Planning.Business.TaskItem/Sync/SyncEngine.cs) reads Google, applies it through the same [ImportStore](../../dotnet/DayByDay.Planning.Business.TaskItem/Persistence/ImportStore.cs) the import uses (one code path matching by Google ID), then pushes the queue in `planning.sync_queue`. Retries double from 30 seconds to 6 hours. An edit made while a push is in flight stays `pending_push`. [SyncWorker](../../dotnet/DayByDay.Api.Host/Sync/SyncWorker.cs) is the only background worker, holds the backup gate lease and does nothing unless enabled.
- **Conflicts.** Both sides changed, or Google refuses for good: state `conflict`, both versions kept, resolved by `keep=mine|google` in the web app, REST (`sync/conflicts`) or MCP (`sync_conflicts`, `sync_resolve`). Never silent.
- **Truncation.** Pushed descriptions are cut at 8,192 characters without splitting a surrogate pair, the full text stays local and `push_truncated` shows in the status.
- **Watch channel.** `POST /api/planning/sync/notify`, connector only, secret stored as a SHA-256 hash.
- **Restore.** Sync tables are never archived, so there is no new archive version. A restore clears them and marks linked records `pending_pull`. The large-restore measurement and decision (keep version 4 and 32 MiB) are in [recovery](../operations/recovery.md#sync-after-a-restore).
- **Migration and grants.** `SyncEngine` in Planning, with column-level grants checked by `tests/native.sh`.
- **Not pushed, by design.** Task list deletes, series repeat rules, task recurrence, new local records (they stay `local_only`).
- **Proof.** `SyncEngineTests`, `SyncWorkerTests`, `BackupSyncRebuildTests`, the MCP planner tests, the web `google-sync` unit and Playwright tests and the OpenAPI drift test. Results are in the [verification record](../verification.md).

### Done: a 180-day limit on planning history

21 December 2026. Record history keeps the text a task or event held before each change, so a database or backup copy carries text the owner has since overwritten. [HistoryRetention](../../dotnet/DayByDay.Planning.Common.Persistence/Retention/HistoryRetention.cs) is an EF Core save interceptor on the planning context. The first save of each hour runs one `ExecuteDelete` that removes history steps older than 180 days. It deletes a whole operation at a time and keeps an operation while any of its steps is inside the window, so a batch is never left half undoable. The records themselves are not touched. There is no background worker, so a quiet installation sweeps on its next write; a failed sweep is logged without any record text and tried again at the next interval, and it never fails the save. The runtime already has `DELETE` on `planning.record_versions` ([native.sh](../../tests/native.sh) checks it), so no migration or grant changed. A restore trims an archive's old history on its first save. Proof: [HistoryRetentionTests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Planning/HistoryRetentionTests.cs) (5: old history removed and recent kept, boundary, whole operations, once an interval, undo still works inside the window). **Left open on purpose:** question history ([knowledge.question_versions](../../dotnet/DayByDay.Knowledge.Common.Persistence/Entities/QuestionVersionEntry.cs)) and attachments have no limit, because question text is the owner's own knowledge base and expiring it is a product decision. Add the same interceptor to the Knowledge context if the owner wants it.

## Open checks that need a live account, a device or another network

- Check [browser notifications](../frontend/README.md#browser-notifications) and [task reminders](../frontend/README.md#repeat-a-task-and-set-reminders) on a phone and a desktop with real site permissions. Verify background delivery delays, lock screen text and whether selecting an alert opens the bell while leaving the entry unread.
- Verify [inline edits](../frontend/README.md#edit-formatted-text) on a physical phone and with a disposable Google account. Check guest notifications, an edit from another client between saves and undo on one recurring event occurrence. Confirm that changing a written date preserves the schedule.
- Confirm [public browser activation](../integrations/cloudflare-tunnel.md#enable-browser-access) from a separate internet connection with the registered Web client. Verify owner-only access, signed-out denials, callback routing, edge cache bypass and sign-out. Check local sign-in independently, then verify the existing machine URL and actual Pub/Sub delivery. Rehearse disabling only the browser hostname. Local OAuth simulations do not establish live reachability.
- Rehearse the [two-way sync](#stage-2-optional-google-sync) against a disposable account (see that section).
- Rehearse [Google authorization](../integrations/google-calendar.md), [schedule consent](../integrations/google-calendar.md#check-task-schedules), token renewal and grant revocation with a disposable account. The installed read-only check covered linked repeats and the next week. Use disposable records to check weekly series across daylight saving changes, edits to one occurrence, native subtasks, scheduled dates and deadlines. Compare links and available dates before and after [day completion](../integrations/google-calendar.md#verify-the-next-task-before-completing-this-day), including different occurrence links, count limits, optional list IDs, timing of the next occurrence, receipt contents and a lost response. Confirm the distinction between an earlier standalone copy and a repeating entry. Verify the private calendar marker and reopen one exception without changing adjacent instances. Review publishing status before relying on continued access to Google. Compare the first Tasks list with the account default, and compare the primary calendar access role with the available actions on a direct event read.
- Test the chosen external client at the [public root](../integrations/cloudflare-tunnel.md#give-a-client-access) with its scoped MCP key. Verify name resolution on the client's network. Confirm its secret storage, discovery, details, failed requests and revocation. A public 401 challenge validates routing only.
- Validate Docker Desktop on macOS, retention requirements for plaintext exports and activity, recovery with a realistic collection, and keyboard and screen-reader use on real devices.
- Check how the chosen client handles conflicting answers and whether it records the question ID and version in decisions. The [measurements on a large collection](#done-measurements-on-a-large-collection-search-columns-the-change-feed-and-the-task-limit) are done.
- Measure Google pagination and request quotas under sustained MCP use against a disposable account. Treat an incomplete activity as uncertain and reconcile it with the provider. The local history queries were measured at 200,000 activity entries.
- Rehearse [Gmail](../integrations/gmail.md) with a disposable account: consent with and without each Gmail permission, including an older grant without `gmail.modify`, `mail_send` with a linked task and event, search with several operators and page tokens, a conversation over 20 messages, an attachment by part ID, a reply and reply all that thread in Gmail and another client, a forward with original files near the 10 MiB bound, draft create, update, send and delete, label create with a palette colour, rename and delete, read, star, archive, important and Trash on messages and conversations, a lost send response, Pub/Sub delivery through the tunnel with the OIDC token, watch renewal near expiry, a history gap and stopping notifications. Measure how long a push takes with several messages against Cloudflare's response timeout. Check [redelivery](../integrations/gmail.md#notification-handling) with a burst larger than 200 messages, several pages, an interrupted review and an expired page token. Reconcile the destination records against the synthetic inbox. Confirm that each new task or event appears once in [Notifications](../frontend/README.md#notifications) after redelivery and that a second browser sees the same read status.
- Rehearse [Sign in with ChatGPT](../integrations/chatgpt.md#connect-chatgpt-to-the-app) in the installed app with the Docker loopback port: first registration, a later sign-in with the issued client, catalogue order and reasoning levels, refresh rotation after an hour, revocation and the plan quota error. Check the quality and cost of sorting with the smallest listed model on real but non-sensitive mail before enabling it for a personal inbox. Include personal requests from people you know, a request with several items, a reply in a thread, a recruiter's interview request with a booking link from a hiring platform, the same request forwarded from another account and sent from a personal address, which should become `Verify, then` tasks, a form request, and sample phishing, fake job offer, gift card and prompt injection messages, and confirm that only the requests become tasks. With `mail_triage_v5`, also confirm that a **Prepare** checklist appears only when the email asks for something beforehand, such as an appointment that names documents to bring or a take-home brief to read, that it stays empty for a bill, a plain request and a newsletter, and that it never adds generic advice or copies a link. Compare the tokens and cost of a small model before and after this version on the same non-sensitive messages, including ones with long tracking links.
- Rehearse the [OpenAI Platform connection](../integrations/openai.md#use-the-openai-platform) with a restricted key for a project with a monthly budget: the key check, the model list, the save check for a reasoning level the model rejects, one sorted message, `openai_quota` once the budget or credit is exhausted, **Remove key** and switching back to the ChatGPT plan. Confirm which restricted permissions the key needs.
- Decide whether the web app needs its own email composer or mailbox view on task and event details. Sending and mailbox changes currently happen through MCP, and sending through a local script.
- Restore a version 3 backup with mail and OpenAI settings on a fresh installation, then sign in again and confirm that the restored models and mail settings are used. Rehearse the [recovery checks](../operations/recovery.md#if-a-restore-fails) after an interruption between a private file write and the database commit.
- Send a disposable message with text, PDF and non-ASCII named attachments through MCP and a local script. Confirm the upload endpoint, the names shown in Gmail and other mail clients, and the time to upload near the 10 MiB bound. Check which assistants can produce base64 files at all.
- Check the web app with a collection of about 20,000 tasks on a physical phone and over a slow connection. The web app still loads every task in one request and filters, sorts and pages them in the browser, while the REST `search` routes and MCP list tools filter and page in PostgreSQL. A measurement chose this. With synthetic data the server answered the full list of 20,000 tasks in 102 ms (10.5 MiB of JSON) and 50,000 in 252 ms (26 MiB), and Chromium on the development machine showed the first page of 20,000 tasks after 0.4 s, narrowed it by a search in 40 ms and jumped to the last page in 80 ms (50,000 tasks: 0.6 s, 60 ms, 120 ms). Run [scale.spec.ts](../../apps/web/tests/scale.spec.ts) with `DAY_MEASURE_SCALE=1` to repeat it. If a phone or a slow link is not fast enough, move the task and event lists to the server `search` routes. That needs exact totals, an action date filter, periods, sorting and a counts endpoint for Today and the week board, and it touches `calendar-view.tsx`, the dashboard, `week-board.tsx` and about twenty Playwright scenarios that mock the whole list.

## Stage 2: optional Google sync

Built (see the [progress entry](#done-stage-2-optional-google-sync)). What stays open:

- Run the sync against a disposable Google account: first run on a copy of real data, an edit on each side, a conflict resolved both ways, a Google-side delete, a revoked grant mid-run and a description over 8,192 characters. Nothing here has touched Google.
- Open a real Calendar watch channel through the public tunnel with `DAY_SYNC_WEBHOOK` and check the notification, the renewal before expiry and that the channel stops after a restore.
- Measure Google request quotas under sustained sync and decide whether the 15-minute poll or the batch of 200 pushes needs a lower default.
- Push what is not pushed today if wanted: task list deletes, series repeat rules (Google Tasks has no repeat API) and creating local-only records in Google.
- Add a Calendar `calendarId` (see below) so a second calendar can sync.
- Stream the archive decode if a real collection ever reaches the 32 MiB limit.
- Leave Gmail on its own connection.

## Stage 3: multi-user and OAuth

Split in two. The OAuth server for MCP clients is built (see the [progress entry](#done-stage-3-oauth-server-for-mcp-clients)). Multi-user is built in three phases, and all three are done (see the [phase 1](#done-stage-3-multi-user-phase-1), [phase 2](#done-stage-3-multi-user-phase-2) and [phase 3](#done-stage-3-multi-user-phase-3) entries). Phase 1 resolves the user from the session and from each OAuth grant, isolates Knowledge, activity and Planning, and adds the People page. Phase 2 gives each member their own Google connection, sync, Gmail, OpenAI key and backups. Phase 3 added the privacy statement, sign-up limits, storage caps and self-removal.

Decisions already made for the multi-user part:

- Sign-in is open to any Google account. That needed abuse limits, per-user quotas and a privacy statement before release, and phase 3 built them.
- The consent and approval screens stay in Canadian English, as the [repository rules](../../AGENTS.md) require.

Still open:

- **Multi-user live checks and limits.** Everything about members that needs a second real account, a device or another network, and every known limit, is in the [review list](#review-list-limits-and-items-to-revisit).
- Rehearse the OAuth flow with a real MCP client: discovery from a `401`, registration, the approval page through the browser hostname, a refresh after 15 minutes, revocation and `DAY_MCP_STATIC_KEY=0`. Check which clients accept a `200` registration response, and whether they send `resource` and the exact redirect URI.
- Decide whether the OAuth routes need per-client rate limits, because one public partition (120 requests a minute) is shared by every caller.

## Review list: limits and items to revisit

Written at the end of multi-user phase 3, 21 December 2026, so the owner or the next agent can decide what to change. Nothing here is a hidden defect: each item is a limit or an unchecked assumption that was seen while building. "Where" names the code or guide that owns it. Cross items off, with the date and the proof, in the same change that fixes them.

### Not verified against anything real

Every multi-user behaviour ran against fakes (Google, Gmail, Pub/Sub, OpenAI) and a disposable PostgreSQL, and the browser tests used mocked responses.

- A **second real Google account** signing in and connecting as a member, including the refusal when the consent account differs from the signed-in one (`google_consent_invalid`). Where: [multi-user.md](../security/multi-user.md#google-gmail-and-sync-for-a-member).
- **Restricted Gmail scopes for a member.** While the Google app is in testing status, a member must be a listed test user, and Google may expire refresh tokens of apps in testing after a short time. Check the publishing status, the test-user list and how long member grants really last before inviting people.
- **Pub/Sub for a second mailbox** through the tunnel with the owner's topic, and the push endpoint's behaviour for an address nobody watches.
- A **real member OpenAI key**: the key check, model list, a sorted message and `openai_quota` for a member's own budget.
- A **PostgreSQL dump restored on another computer** without `user-grants.key`: members should see `google_reconnect` and reconnect. Not rehearsed.
- The **sign-up limits under real traffic**: the real sign-in page at a real origin for `full` and `limited`, and the hourly window against a real clock. Tests use a fake clock and mocked redirects.
- A **real MCP client** through the OAuth server, as the [Stage 3 list](#stage-3-multi-user-and-oauth) already says, now also approving as a member.
- **Firefox, WebKit and a phone** for the Privacy tab, the account removal dialog and the sign-in messages. Only Chromium ran.
- **Google quotas under sustained sync** with several members: the worker visits each member in turn and every member uses the owner's one Google client, so quota is shared.
- Account removal against **real Google and OpenAI side effects**: nothing is revoked there (by design), and no one has confirmed that a removed member's Gmail watch stops.

### Known limits of the design

- **Sync and Gmail are installation-wide.** One Gmail sync runs at a time (`mail_sync_busy`, 503). The sync worker visits the owner and then each member on a 30-second tick, so many members lengthen every round. Where: [SyncWorker](../../dotnet/DayByDay.Api.Host/Sync/SyncWorker.cs), [MailPushSync](../../dotnet/DayByDay.Mail.Business.Message/Sync/MailPushSync.cs). Decide on a per-member queue if more than a handful of members sync.
- **Restore waits for everyone.** A restore holds the backup gate until no request is running (`backup_busy`), for the whole installation, so one member's restore pauses everyone else.
- **A full archive folder blocks a restore.** A restore saves a safety copy first. A member at their archive cap (10) gets `backup_limit` until they delete one. The error does not say why a restore failed.
- **Restores and imports can pass a cap.** A restore, a Google import or sync and the duplicate made by completing a repeating task are not counted against `DAY_MEMBER_*` caps. There is no byte-level disk quota: only per-record sizes, the 32 MiB archive limit and the counts.
- **The hourly limit counts surviving accounts.** A person can join, remove their account and join again without using up the hour, and a removed account no longer counts. The limits are global, not per address or per Google account age, and Google, not DayByDay, decides who has a verified email. Add a persistent sign-up log only if abuse shows up.
- **Task, event and archive caps are not atomic.** Only the sign-up limits and the question cap hold a lock. Simultaneous creations by one member can pass a task, event or archive cap by a few. That is acceptable for a disk guard, but it is not an exact quota.
- **Members cannot use the task schedule (occurrences) consent**, run setup, pick another Google account or sign in with ChatGPT. These are `owner_only`.
- **A member can see the owner's push hostname.** The member's `GET /api/mail` status carries the Pub/Sub push endpoint that the owner configured. It is not a secret credential but it names the owner's public hostname. Strip it for members if that matters.
- **Plaintext on the host.** A member's OpenAI key is a mode `0600` file without encryption, and the owner runs the computer, so the owner can read files, database rows and archives. Google grants are encrypted, but the key sits on the same disk. The [privacy statement](../security/privacy.md#what-the-owner-can-and-cannot-see) says this. If that is not acceptable, encrypt OpenAI keys with the same vault and add a per-member key held by the member.
- **Question history and attachments are never trimmed** (the owner's earlier decision), so a member's question history grows until the question cap or removal.
- **Rate limits count requests, not people.** One shared public OAuth quota (120 a minute) and one 30-a-minute quota on sign-in routes serve everyone. See the per-client OAuth rate-limit question below.
- **Disabled members still count** toward `DAY_MAX_MEMBERS` until the owner removes them.
- **Statement wording.** The statement has no contact field, no version number kept per account and no record that a member read it. Adding a record needs a column and a migration. There is no automated check that [privacy.md](../security/privacy.md) and [privacy.tsx](../../apps/web/src/domains/settings/privacy.tsx) say the same thing, and nobody outside the project has reviewed the statement as a legal text.
- **Default sign-up.** Open sign-up with 25 members is a policy choice, not a measurement. The alternatives are closed by default with an owner invitation (add a pending email list to `security.users`), an email-domain allow-list and an approval queue. Revisit it after the first real members.

### Test gaps

- No test captures and restores with a second user's planning rows present in the same database for the same installation, apart from the scoping fix's own test.
- The sign-up limit tests share one database, so they compute baselines from existing rows. A parallel test run that adds members could still make them fail.
- `MailboxTests.SearchReadsHeadersOnlyAndSkipsMessagesRemovedMeanwhile` failed once in an earlier run and passed in the others. The cause is not known.
- The Playwright tests mock `/api/account/removal` and the sign-in redirects. No browser test runs a real removal.

### Older open items, collected

- Per-client rate limits for the public OAuth routes ([Stage 3](#stage-3-multi-user-and-oauth)).
- Calendar `calendarId` and a second calendar in sync ([Smaller open items](#smaller-open-items)).
- Series repeat rules, task list deletes and new local records are not pushed to Google ([Stage 2](#stage-2-optional-google-sync)).
- Streaming the archive decode when a collection reaches the 32 MiB limit.
- Gmail stays on its own connection.
- Reminders reach only an open tab. Delivery to a closed browser needs a push service or a new worker job.
- The web app loads every task in one request. Move to the server `search` routes if a phone is too slow with about 20,000 tasks.
- The [checks that need a live account, a device or another network](#open-checks-that-need-a-live-account-a-device-or-another-network).

## Smaller open items

- The web event editor now sets guests, which are saved with the event and never emailed. The task editor sets [repeat rules and reminders](../frontend/README.md#repeat-a-task-and-set-reminders). A reminder is stored and shown, and an open tab announces it when it falls due, but nothing reaches a phone or computer that has the app closed. The Stage 2 worker only syncs with Google: delivery without an open tab would need a push service or a new worker job.
- Task lists can be created, renamed and deleted from the web app, REST and MCP. Calendars cannot: every event is stored in one primary calendar and the event contracts name no calendar. Managing calendars needs a `calendarId` on events, on every event route and tool, and a calendar picker in the editor and in Calendar. Stage 2 now syncs events, so this is the natural next step.
