# Remaining work

Everything here is open. Built behaviour is described in the guide that owns it, and what was observed when it was built is in the [verification record](../verification.md): read both before claiming support. Cross an item off in the same change that closes it, with the date and the proof, and keep business rules and configuration in their guides, never in this list.

How the list is organised: the checks that need a live account, a device or another network come first (a development checkout cannot run them, so an agent can only prepare the local part and say what it observed), then what stays open for Google sync, OAuth and multi-user, the review list of limits, and the open work on files and Admin.

## Open checks that need a live account, a device or another network

- Check [browser notifications](../frontend/README.md#browser-notifications) and [task reminders](../frontend/README.md#repeat-a-task-and-set-reminders) on a phone and a desktop with real site permissions. Verify background delivery delays, lock screen text and whether selecting an alert opens the bell while leaving the entry unread.
- Verify [inline edits](../frontend/README.md#edit-formatted-text) on a physical phone and with a disposable Google account. Check guest notifications, an edit from another client between saves and undo on one recurring event occurrence. Confirm that changing a written date preserves the schedule.
- Confirm [public browser activation](../integrations/cloudflare-tunnel.md#enable-browser-access) from a separate internet connection with the registered Web client. Verify owner-only access, signed-out denials, callback routing, edge cache bypass and sign-out. Check local sign-in independently, then verify the existing machine URL and actual Pub/Sub delivery. Rehearse disabling only the browser hostname. Local OAuth simulations do not establish live reachability.
- Rehearse the [two-way sync](#stage-2-optional-google-sync) against a disposable account (see that section).
- Rehearse [Google authorization](../integrations/google-calendar.md), [schedule consent](../integrations/google-calendar.md#check-task-schedules), token renewal and grant revocation with a disposable account. The installed read-only check covered linked repeats and the next week. Use disposable records to check weekly series across daylight saving changes, edits to one occurrence, native subtasks, scheduled dates and deadlines. Compare links and available dates before and after [day completion](../integrations/google-calendar.md#verify-the-next-task-before-completing-this-day), including different occurrence links, count limits, optional list IDs, timing of the next occurrence, receipt contents and a lost response. Confirm the distinction between an earlier standalone copy and a repeating entry. Verify the private calendar marker and reopen one exception without changing adjacent instances. Review publishing status before relying on continued access to Google. Compare the first Tasks list with the account default, and compare the primary calendar access role with the available actions on a direct event read.
- Test the chosen external client at the [public root](../integrations/cloudflare-tunnel.md#give-a-client-access) with its scoped MCP key. Verify name resolution on the client's network. Confirm its secret storage, discovery, details, failed requests and revocation. A public 401 challenge validates routing only.
- Validate Docker Desktop on macOS, retention requirements for plaintext exports and activity, recovery with a realistic collection, and keyboard and screen-reader use on real devices.
- Check how the chosen client handles conflicting answers and whether it records the question ID and version in decisions. The [measurements on a large collection](../frontend/README.md#large-collections) are done.
- Measure Google pagination and request quotas under sustained MCP use against a disposable account. Treat an incomplete activity as uncertain and reconcile it with the provider. The local history queries were measured at 200,000 activity entries.
- Rehearse [Gmail](../integrations/gmail.md) with a disposable account: consent with and without each Gmail permission, including an older grant without `gmail.modify`, `mail_send` with a linked task and event, search with several operators and page tokens, a conversation over 20 messages, an attachment by part ID, a reply and reply all that thread in Gmail and another client, a forward with original files near the 10 MiB bound, draft create, update, send and delete, label create with a palette colour, rename and delete, read, star, archive, important and Trash on messages and conversations, a lost send response, Pub/Sub delivery through the tunnel with the OIDC token, watch renewal near expiry, a history gap and stopping notifications. Measure how long a push takes with several messages against Cloudflare's response timeout. Check [redelivery](../integrations/gmail.md#notification-handling) with a burst larger than 200 messages, several pages, an interrupted review and an expired page token. Reconcile the destination records against the synthetic inbox. Confirm that each new task or event appears once in [Notifications](../frontend/README.md#notifications) after redelivery and that a second browser sees the same read status.
- Check the quality and cost of sorting with the smallest listed model on real but non-sensitive mail before enabling it for a personal inbox. Include personal requests from people you know, a request with several items, a reply in a thread, a recruiter's interview request with a booking link from a hiring platform, the same request forwarded from another account and sent from a personal address, which should become `Verify, then` tasks, a form request, and sample phishing, fake job offer, gift card and prompt injection messages, and confirm that only the requests become tasks. With `mail_triage_v5`, also confirm that a **Prepare** checklist appears only when the email asks for something beforehand, such as an appointment that names documents to bring or a take-home brief to read, that it stays empty for a bill, a plain request and a newsletter, and that it never adds generic advice or copies a link. Compare the tokens and cost of a small model before and after this version on the same non-sensitive messages, including ones with long tracking links.
- Rehearse the [OpenAI Platform setup](../integrations/openai.md#use-the-openai-platform) with a restricted key for a project with a monthly budget: `./daybyday openai configure`, a restart, the read-only status, one sorted message, `openai_quota` once the budget or credit is exhausted and a wrong or unavailable model. Confirm which restricted permissions the key needs.
- Restore a version 3 backup with mail and OpenAI settings on a fresh installation, then sign in again and confirm that the restored models and mail settings are used. Rehearse the [recovery checks](../operations/recovery.md#if-a-restore-fails) after an interruption between a private file write and the database commit.
- Send a disposable message with text, PDF and non-ASCII named attachments through MCP and a local script. Confirm the upload endpoint, the names shown in Gmail and other mail clients, and the time to upload near the 10 MiB bound. Check which assistants can produce base64 files at all.
- Check the web app with a collection of about 20,000 tasks on a physical phone and over a slow connection. The web app [loads every task in one request](../frontend/README.md#large-collections) by decision, so a device that is too slow is the trigger to move the task and event lists to the server `search` routes.

## Files and Admin

Admin, its variables and the object store are built and checked locally (see the [Admin guide](../operations/admin.md), [object storage](../backend/object-storage.md) and the [verification record](../verification.md#admin-variables-and-object-storage)). What stays open:

- **The vault key and the owner's pinned Google account have no recovery command.** The backend keeps no file, so every secret is an environment variable or a row. `DAY_VAULT_KEY` (installer file `app/vault-key`) is the one secret that cannot be recreated: a lost key makes every stored Google grant unreadable and each person connects Google again. The owner's first sign-in also pins their Google account ID in `security.users`, and no command resets that pin, so a deleted and recreated Google account needs an [isolated restore](../operations/recovery.md#recover-google-sign-in). A command to rotate the vault key (re-seal every grant) and one to clear the pin are not built.
- **No provider other than the bundled MinIO has run.** The contract tests ran against MinIO built from source in a disposable container. Nothing ran against Amazon S3, an Azure gateway or any other S3 service, and an Azure Blob adapter is not built (one class implementing `IObjectStore`).
- **The bundled store has no upstream.** MinIO's repository is archived, so the image is built from its last release and gets no fixes. Decide on a maintained replacement (another S3 server, or a managed bucket) before it matters, and scan `daybyday-storage:minio` with Trivy when the scanner is installed (it was not run).
- **An upgrade of a real installation has not been rehearsed.** The `PrivateState` migration, the move of private state into PostgreSQL and the move of every setting into environment variables ran against synthetic data in a disposable PostgreSQL and a disposable Docker project. Nothing is imported from the old `google`, `mcp`, `openai` and `chatgpt` folders: the owner connects Google again, enters the mail settings again and reissues the MCP key ([steps](../operations/README.md#maintenance-incidents-and-removal)). Rehearse the attachment move and these steps on a restored copy of the owner's database before relying on them.
- **Database attachment bytes stay until the owner moves them.** Rows written before the store existed keep `content` until **Admin → Storage → Move** copies them. This release no longer reads an old `backups` folder.
- **No byte quota and no automatic sweep in Storage.** Only per-record sizes and the member limits bound what is stored, and unused files are removed only when the owner presses **Remove unused files**.
- **Admin on other browsers and a phone.** Only Chromium ran. Firefox, WebKit and a physical phone are unchecked.
- **Owner-only parts of Settings could move to Admin:** the Google client and schedule consent, the Pub/Sub topic and the MCP key rotation. They stay in Settings because members use the same tabs for their own grants.
- **A variable changed on a live installation under real traffic** has not been observed. Tests cover the 5-second copy and the immediate invalidation.

## Stage 2: optional Google sync

Built, described in [two-way sync](../integrations/google-calendar.md#two-way-sync). What stays open:

- Run the sync against a disposable Google account: first run on a copy of real data, an edit on each side, a conflict resolved both ways, a Google-side delete, a revoked grant mid-run and a description over 8,192 characters, a new local list, task and event, a deleted list and a series with a repeat rule (those were only created against an in-memory Google). Nothing here has touched Google.
- Open a real Calendar watch channel through the public tunnel with the `DAY_SYNC_WEBHOOK` variable and check the notification, the renewal before expiry and that the channel stops after a restore.
- Measure Google request quotas under sustained sync and decide whether the 15-minute poll or the batch of 200 pushes needs a lower default.
- Stream the archive decode if a real collection ever reaches the 32 MiB limit.

## Stage 3: multi-user and OAuth

The OAuth server for MCP clients and multi-user sign-in are built ([OAuth](../integrations/oauth.md), [People and member accounts](../security/multi-user.md)). Still open:

- **Multi-user live checks and limits.** Everything about members that needs a second real account, a device or another network, and every known limit, is in the [review list](#review-list-limits-and-items-to-revisit).
- Rehearse the OAuth flow with a real MCP client: discovery from a `401`, registration, the approval page through the browser hostname, a refresh after 15 minutes, revocation and turning off `DAY_MCP_STATIC_KEY`. Check which clients accept a `200` registration response, and whether they send `resource` and the exact redirect URI.
- **Retire the owner's older MCP addresses** (the bare hostname and `/api/mcp`) once every connector uses `https://<hostname>/<user ID>`. They name no user and serve only the owner so that connectors set up earlier keep working. Removing them needs the owner to move each connector first, so the decision is the owner's. The per-user address has run only against the Compose drill and the tests (a fake connector, no real Cloudflare route, no real MCP client): check that a real assistant keeps the path when it discovers metadata, and that its OAuth `resource` carries the user ID.

## Review list: limits and items to revisit

Each item is a limit or an unchecked assumption that was seen while building, so the owner or the next agent can decide what to change. Nothing here is a hidden defect. "Where" names the code or guide that owns it. Cross items off, with the date and the proof, in the same change that fixes them.

### Not verified against anything real

Every multi-user behaviour ran against fakes (Google, Gmail, Pub/Sub, OpenAI) and a disposable PostgreSQL, and the browser tests used mocked responses.

- A **second real Google account** signing in and connecting as a member, including the refusal when the consent account differs from the signed-in one (`google_consent_invalid`). Where: [multi-user.md](../security/multi-user.md#google-gmail-and-sync-for-a-member).
- **Restricted Gmail scopes for a member.** While the Google app is in testing status, a member must be a listed test user, and Google may expire refresh tokens of apps in testing after a short time. Check the publishing status, the test-user list and how long member grants really last before inviting people.
- **Pub/Sub for a second mailbox** through the tunnel with the owner's topic, and the push endpoint's behaviour for an address nobody watches.
- A **real OpenAI key shared by several users**: the status, a sorted message for a member and `openai_quota` once the one budget runs out. The owner pays for every member, so closing sign-up in Admin is the only brake.
- A **PostgreSQL dump restored on another computer** without `DAY_VAULT_KEY`: everyone should see `google_reconnect` and reconnect. Not rehearsed.
- The **sign-up limits under real traffic**: the real sign-in page at a real origin for `full` and `limited`, and the hourly window against a real clock. Tests use a fake clock and mocked redirects.
- A **real MCP client** through the OAuth server, as the [Stage 3 list](#stage-3-multi-user-and-oauth) says, now also approving as a member.
- **Firefox, WebKit and a phone** for the Privacy tab, the account removal dialog and the sign-in messages. Only Chromium ran.
- **Google quotas under sustained sync** with several members: the worker syncs up to `DAY_SYNC_PARALLEL` members at once and every member uses the owner's one Google client, so quota is shared. Nothing has measured it.
- **Creating and deleting at real Google.** The new local lists, tasks and events, the list deletes and the repeat rule of a series (see [two-way sync](../integrations/google-calendar.md#two-way-sync)) ran only against an in-memory Google, so Google's real answers to a create, a delete of a non-empty list and an `RRULE` are unchecked.
- **The OAuth address limit behind the real tunnel.** The tests send `CF-Connecting-IP` from a fake trusted peer. Nobody has checked what the real connector sends.
- **The removal pause with real work.** The test holds a lease. A real sync run or Gmail window stopping at its next step has not been timed against a real provider.
- Account removal against **real Google and OpenAI side effects**: nothing is revoked there (by design), and no one has confirmed that a removed member's Gmail watch stops.

### Known limits of the design

What remains after the follow-up. Each item is a limit or an unchecked assumption that was seen while building.

- **Sync runs in parallel but shares one Google client.** `DAY_SYNC_PARALLEL` (default 4) users sync at once on a 30-second tick and every user uses the owner's one client and its quota, so a high number only helps while Google answers quickly. Where: [SyncWorker](../../dotnet/DayByDay.Api.Host/Sync/SyncWorker.cs). Measure it with real accounts before raising the default.
- **Members cannot use the task schedule (occurrences) consent or pick another Google account.** These are `owner_only`.
- **No byte-level disk quota.** Only per-record sizes, the 32 MiB archive limit (10 archives for each member) and the counts bound what a member stores. Attachments have no limit of their own beyond that, and they are never trimmed.
- **The owner can read member data on the computer.** This is decided and declared in the [privacy statement](../security/privacy.md#what-the-owner-can-and-cannot-see). Google grants are encrypted in the database, but the vault key sits on the same computer, so the encryption protects a copied dump and not the administrator.
- **A member's question history is trimmed at 180 days and the owner's is not.** Planning history is trimmed for everyone.
- **Rate limits count requests, not people.** Each signed-in user has a web quota of 600 a minute, the sign-in routes share 30 a minute and the OAuth routes count by address, client and a shared ceiling (see [Protocol details](../integrations/oauth.md#protocol-details)). The limits are per process and reset on restart.
- **A removal can answer `backup_busy`.** It pauses the member's work and waits up to 20 seconds. If a run does not end, access is already blocked and the same request can be repeated.

### Test gaps

- **No browser test runs a real removal or a real sign-up refusal.** The Playwright tests mock `/api/account/removal` and the sign-in redirects. The real pipeline is covered over HTTP, without a browser, by `AccountRemovalHostTests`. A browser flow against a disposable host needs a fixture for the Google provider that the Playwright setup does not have.
- **Nothing runs the backup and sync paths with a second real Google account.** See the list above.

### Older open items, collected

- Streaming the archive decode when a collection reaches the 32 MiB limit.
- The [checks that need a live account, a device or another network](#open-checks-that-need-a-live-account-a-device-or-another-network).
- A **pause of a member's work during removal** depends on the single application process, like the restore gate.
