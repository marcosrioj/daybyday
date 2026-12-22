# Connect Google Tasks and Google Calendar

Use the Gmail account chosen during installation to open [DayByDay locally](https://localhost:7443/) or through the [optional browser tunnel](cloudflare-tunnel.md). The host's environment holds the Google Web client and the owner's address. Signing in requests only `openid email`, and a separate consent under **Settings → Google** connects Google Tasks and the primary Google Calendar. You can still sign in when the integration grant has expired or you have disconnected it. DayByDay keeps its own tasks and events. The connection is how you [import](#import-from-google) existing Google records and, for read-only repeat rules, how the [schedule check](#check-task-schedules) works. Nothing the app changes is written back to Google yet.

## Configure Google Cloud

Use a dedicated project in the [Google Cloud console](https://console.cloud.google.com/). Keep that project selected throughout.

1. Open **APIs & Services → Library**. Search for **Google Calendar API**, open it and click **Enable**. Repeat for **Google Tasks API**. Both must be enabled in the same project. See [Enable Google Workspace APIs](https://developers.google.com/workspace/guides/enable-apis).
2. Open **Google Auth Platform**. If prompted, click **Get Started**. Under **Branding**, enter the app name DayByDay and your support email. Under **Audience**, select **External** for personal Gmail. Supply a contact email, accept the policy and finish creating the configuration.
3. For initial testing, keep the publishing status at **Testing**. In **Audience → Test users → Add users**, enter the exact Gmail address you will use as the DayByDay owner and save. Follow Google's [consent setup guide](https://developers.google.com/workspace/guides/configure-oauth-consent).
4. Open **Data Access → Add or Remove Scopes**. Select the four scopes below. Use the full scope value to find a permission if needed. Click **Update**, then **Save**.

| Scope                                                   | What DayByDay uses it for                                                                                                                                             |
| ------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `openid`                                                | [OpenID Connect](https://developers.google.com/identity/openid-connect/openid-connect) provides the identity token and Google account ID.                             |
| `https://www.googleapis.com/auth/userinfo.email`        | The `email` sign-in scope provides the verified Gmail address.                                                                                                        |
| `https://www.googleapis.com/auth/tasks`                 | [Google Tasks](https://developers.google.com/workspace/tasks/auth) allows reading lists and creating, editing, completing, reopening and deleting tasks.              |
| `https://www.googleapis.com/auth/calendar.events.owned` | [Google Calendar](https://developers.google.com/workspace/calendar/api/auth) allows managing events on owned calendars. DayByDay only addresses the primary calendar. |

Initial setup and ordinary integration consent also request three optional Gmail scopes. For [Gmail features](gmail.md#allow-gmail), enable the Gmail API and add the scopes under **Data Access**. DayByDay needs both `https://www.googleapis.com/auth/gmail.send` and `https://www.googleapis.com/auth/gmail.readonly` to send and read mail. Add `https://www.googleapis.com/auth/gmail.modify` for drafts, labels, read status, stars, archive and Trash. You can decline Gmail access and still connect Tasks and Calendar. The separate [task schedule grant](#check-task-schedules) requests no Gmail permissions.

## Create a web client

1. In **Google Auth Platform → Clients → Create Client**, select **Web application** and give it a name such as DayByDay. See [Create OAuth credentials](https://developers.google.com/workspace/guides/create-credentials).
2. Under **Authorized redirect URIs → Add URI**, register the first address exactly, without a trailing slash. For [browser access through the tunnel](cloudflare-tunnel.md), add the second address to **the same Web application client**. To update an existing client, open it under **Clients**, keep the original URI, add the second URI and save. Leave **Authorized JavaScript origins** empty. DayByDay sends the callback for the origin that started the request in both OAuth steps.

   ```text
   https://localhost:7443/api/session/google/callback
   https://daybyday.marcoslima.ca/api/session/google/callback
   ```

3. For a new client, click **Create** and download the client JSON immediately. Google's [web server OAuth guide](https://developers.google.com/identity/protocols/oauth2/web-server) explains secret handling. Store the file privately outside the repository, give the client to the host as described under [Give the client to the host](#give-the-client-to-the-host) and delete the download. Adding a redirect URI to an existing client changes nothing in DayByDay.

## Give the client to the host

The host reads the Web client from its environment. The browser never receives, asks for or stores it, and the database holds no copy.

| Variable                            | Meaning                                                                                                            |
| ----------------------------------- | ------------------------------------------------------------------------------------------------------------------ |
| `DAY_OWNER_EMAIL`                   | The Gmail address that may become the owner. The installer sets it.                                                |
| `DAY_GOOGLE_CLIENT_ID`              | The Web client's ID, for sign-in and for Tasks, Calendar and Gmail.                                                |
| `DAY_GOOGLE_CLIENT_SECRET`          | The Web client's secret.                                                                                           |
| `DAY_GOOGLE_SCHEDULE_CLIENT_ID`     | Optional. A second Web client for [task schedules](#check-task-schedules).                                         |
| `DAY_GOOGLE_SCHEDULE_CLIENT_SECRET` | Optional. Its secret.                                                                                              |
| `DAY_VAULT_KEY`                     | A 32-byte key in base64 that encrypts every stored Google grant. See [below](#disconnect-and-protect-credentials). |

With the Docker installation, save the client from the downloaded file and start the services again:

```sh
./daybyday google configure --client "$HOME/Downloads/client_secret.json"
./daybyday up
```

The command checks that the file is a Web application client with the local callback and any saved browser callback, then writes the ID and secret to `DAY_HOME/day.env` (mode `0600`). `./daybyday up` passes them to the application as environment variables, and the container has no volume. Add the optional schedule client to the same file as `DAY_GOOGLE_SCHEDULE_CLIENT_ID=` and `DAY_GOOGLE_SCHEDULE_CLIENT_SECRET=` lines, and the installer generates `DAY_VAULT_KEY` once. Without a client the sign-in page says that Google is not set up on this host and offers nothing to type.

## First use and sign-in

1. Give the client to the host as above, start it and open the installed app in a trusted browser at [localhost](https://localhost:7443/) or at [the public address](https://daybyday.marcoslima.ca/) after enabling web access. The development demo uses sample data.
2. Select **Sign in with Google** and choose the configured Gmail account using its primary spelling, including dots. This asks for identity alone. Enter your Google password only at Google. Return in the same browser within five minutes.
3. The account whose verified email is `DAY_OWNER_EMAIL` becomes the owner. Its first sign-in pins the Google account ID in `security.users`, so a later sign-in with the same address but another Google account is refused (`google_consent_invalid`). Anyone else signs in as a [member](../security/multi-user.md) while sign-up is open, and is refused when it is closed.
4. Open **Settings → Google** and select **Sign in with Google** there to connect Tasks and Calendar. Approve both. Gmail is optional. The refresh token goes to the encrypted store and the page shows **Connected**. Check a task and an event to verify live access. Use disposable records for any write rehearsal. If you cancel or authorization fails, start again. Each attempt has its own state and browser cookie.
5. On later visits and after updates, select **Sign in with Google**. The app returns you to the requested page. This flow requests identity alone, skips the forced consent prompt and leaves integration grants unchanged.

Google's [Testing exception](https://support.google.com/cloud/answer/15549945?hl=en) allows identity-only authorization even for accounts outside the test user list. DayByDay always checks ownership itself. For an External app in Testing, broader integration consent still requires a test user and normally expires after seven days.

The [connection service](../../dotnet/DayByDay.Api.Host/Configuration/GoogleConnection.cs) binds each request to its origin, exact callback, purpose, client and browser using single-use state, S256 PKCE and a nonce. The [identity verifier](../../dotnet/DayByDay.Api.Host/Configuration/GoogleIdentity.cs) validates the [Google signature and claims](https://developers.google.com/identity/gsi/web/guides/verify-google-id-token), including issuer, audience, expiry, subject, nonce and verified email. An integration consent must come from the Google account the user signed in with. For the owner that is the pinned subject.

## Connect from Settings

Open **Settings → Google** after signing in. To connect or to renew access, select **Sign in with Google** and approve the planning permissions. The [Google Cloud redirect addresses](#create-a-web-client) are listed on the same page for the owner, so you can check both before you use the public hostname. After consent you return to Settings. Check the address and connection badge. A saved grant alone cannot confirm a live provider request.

### Optional terminal setup

For a new installation, the first command selects the Gmail account permitted to sign in. Replace the example address with your exact Gmail address. Skip this command if DayByDay is already installed.

```sh
./setup.sh --owner owner@gmail.com
```

To replace the Web client from a trusted host terminal, run the commands in [Give the client to the host](#give-the-client-to-the-host) from the project root with the correct installation selected. The new client replaces the saved one. Keep the old file privately in case you need to repeat the command to roll back. Restarting briefly stops the app and connector.

The [installer](../../devops/local/docker/cli.py) checks the local callback and any configured browser callback. Sign in at [localhost](https://localhost:7443/), then complete integration consent under **Settings → Google**. See [local recovery](../operations/recovery.md) for a lost client or vault key.

## Members connect their own Google account

A [member](../security/multi-user.md) opens **Settings → Google** and chooses **Connect Google**. The consent page uses the owner's web client and asks for Tasks, Calendar and the Gmail permissions described in [Gmail](gmail.md#members). The member must consent with the account they signed in with, so no one attaches another person's account. The refresh token is stored encrypted for that member (see [Google, Gmail and sync for a member](../security/multi-user.md#google-gmail-and-sync-for-a-member)). Import and two-way sync then run for them alone: the worker syncs each member with a grant in a scope of their own, up to `DAY_SYNC_PARALLEL` users at the same time. A member cannot change the client or use the task schedule consent. Disconnecting removes only their grant and keeps their records. A user without a grant gets `google_reconnect` from Google routes.

## Check task schedules

The standard Google Tasks connection works on its own. To read scheduled occurrences and available repeat rules, configure the optional [Google Tasks MCP service](https://developers.google.com/workspace/tasks/guides/configure-mcp-server). This outbound connection is independent of the [DayByDay MCP endpoint](mcp.md). It requires no tunnel or DayByDay access key.

1. Connect Tasks and Calendar first. Enable the **Google Tasks MCP API** (`tasksmcp.googleapis.com`) in Google Cloud. Under **Data Access**, add `https://www.googleapis.com/auth/tasks.readonly` alongside the identity and email scopes.
2. Create a separate OAuth **Web application** client. Select **Use this client for an AI-powered agent**. Register `https://localhost:7443/api/session/google/callback`. To start schedule consent through the tunnel, also register `https://daybyday.marcoslima.ca/api/session/google/callback` on this separate client. Keep the original client for standard Tasks and Calendar access.
3. Add its ID and secret to the host as `DAY_GOOGLE_SCHEDULE_CLIENT_ID` and `DAY_GOOGLE_SCHEDULE_CLIENT_SECRET` (in `DAY_HOME/day.env` for the Docker installation) and restart. Without them **Settings → Google → Task schedules and repeats** says that the host has no separate client and offers nothing to press.
4. In **Settings → Google → Task schedules and repeats**, select **Sign in with Google** and use the same Google account. The host checks the verified subject against the owner's pinned subject and rejects a reused client or broader scope. The schedule grant is kept inside the owner's grant.
5. Choose **Check schedules** in **Calendar**. Set the first date and a window of 1, 7, 30 or 62 days. **Today** selects only the current day. The search filters these results across lists, including completed tasks.

The [schedule reader](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTaskOccurrences.cs) calls only [list_tasks](https://developers.google.com/workspace/tasks/reference/mcp/tools_list/list_tasks). It requests scheduled dates, skips deleted tasks and reads at most 50 pages of 100 records. The [repeat description](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTaskRecurrence.cs) describes a returned rule. An absent rule is inconclusive. If Google requires additional interactive approval, check the record directly in Google Tasks. No approval is submitted automatically.

## Disconnect and protect credentials

Choose **Settings → Google → Disconnect Google** and confirm. This deletes your encrypted grant, including optional schedule and Gmail access. Stop [Gmail notifications](gmail.md#receive-new-email) first. The client stays in the host's environment for reconnection. Existing Google tasks and events stay at Google. [MCP clients](mcp.md) lose Google access for subsequent requests. Closing a tab or choosing **Sign out** leaves the provider connected. Signing out ends only the current browser session at that origin.

The backend keeps no Google file. Where each piece lives:

| Piece                                | Where                                                                                                                                                    |
| ------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Client ID and secret, owner address  | The host's environment (`DAY_GOOGLE_*`, `DAY_OWNER_EMAIL`). In Docker they come from `DAY_HOME/day.env` and `DAY_HOME/app/owner-email` on the computer.  |
| Each user's refresh token and scopes | `security.google_grants`, one row for each user, sealed with AES-256-GCM. The user ID is the associated data, so a payload copied to another user fails. |
| The key that seals them              | `DAY_VAULT_KEY` in the host's environment. It is not in the database, so a database export alone reveals no token.                                       |
| The owner's Google account ID        | `security.users`, pinned at the owner's first sign-in.                                                                                                   |
| Mail settings, watch progress        | `security.user_documents` (see [Gmail](gmail.md#where-the-mail-state-lives)).                                                                            |

The [grant vault](../../dotnet/DayByDay.Security.Business.Session/Users/GoogleGrantVault.cs) opens a payload only with its own key and user ID. A host with no valid key opens nothing and answers `google_reconnect`, so the user connects again. **Keep `DAY_VAULT_KEY` with the same care as a password and back it up separately from database exports.** A database restored on a computer with another key keeps its records, and every Google connection asks to be connected again.

**The client secret, the vault key and the Docker `day.env` hold plaintext secrets** on the host computer. Keep their permissions at `0600` and directories at `0700`. Use disk encryption, keep files out of cloud sync and never share client JSON, callback URLs, authorization codes or tokens.

To revoke access at Google, remove DayByDay from [Google Account connections](https://myaccount.google.com/connections). On suspected exposure, follow the [security guide](../security/README.md).

## Import from Google

Tasks and events are local records. Open **Settings → Google → Import from Google** after connecting. **Preview import** runs every step inside a transaction and rolls it back, so you can read the counts first. **Import from Google** keeps the result. The same operations exist as `GET /api/planning/sync/import-preview` and `POST /api/planning/sync/import`.

- The report lists task lists, tasks, subtasks, open tasks, events, repeating series and changed occurrences for DayByDay before, Google and DayByDay after, plus how many records were created, updated, left unchanged or skipped.
- The import is idempotent. It matches a record by its Google ID, so running it again changes only what Google changed. Google IDs, list order, subtasks, completion, deadlines and links are kept. A repeating task found through the [read-only schedule check](#check-task-schedules) is matched to its list task by list, title and scheduled date. A schedule with no matching task becomes a local repeating task with the Google ID `mcp/<id>`. Events are read as series with their changed and cancelled occurrences.
- A record you edited in DayByDay after importing it has the sync state `pending_push`. A later import skips it and counts it as skipped while Google's copy is unchanged. If Google's copy changed too, the record becomes a [conflict](#two-way-sync). The import never overwrites a local edit.
- Local descriptions may hold 200,000 characters, well above Google's 8,192. Imported descriptions are never truncated. The [two-way sync](#two-way-sync) flags any description it shortens when pushing.
- Disconnected accounts import nothing and report `connected: false`.
- A member's [task and event limits](../security/multi-user.md#limits-for-open-sign-up) count what the import adds. An import (or its preview) that would take a member past a limit is refused whole with `task_limit` or `event_limit` (409) and keeps nothing, because the whole import is one transaction. The owner is never limited. The [ongoing sync](#two-way-sync) never refuses: it skips the new Google records that no longer fit, adds a note to the run and shows the count in the sync status (`overLimitTasks`, `overLimitEvents`) and in **Settings → Google sync**, and it copies them once a deletion makes room.
- Verify the importer with the [synthetic import tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Planning/GoogleImportTests.cs) and the [limit tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Planning/ImportLimitTests.cs). They use fake Google responses and a disposable database. Do not rehearse an import against the owner's live database as a fixture.

## Two-way sync

Sync is on by default and does nothing until Google is connected. Turn the `DAY_SYNC` variable off in [Admin → Variables](../operations/admin.md#variables) to stop it (`DAY_SYNC_WEBHOOK`, `DAY_SYNC_POLL_MINUTES` and `DAY_SYNC_PARALLEL` are variables there too, and a change applies at once). With it off, edits stay local and **Settings → Google → Google sync** says so. With it on, which is the default, a run reads Google first, applies what changed, then pushes your edits. **Sync now** and `POST /api/planning/sync/run` start a run at once, and the MCP tool `sync_run` does the same.

- **Who runs together.** The worker ticks every 30 seconds and asks each user in turn whether a run is due. It syncs up to `DAY_SYNC_PARALLEL` users at the same time (1 to 32, default 4). `1` is the earlier behaviour: the owner first, then each member. Each user runs in a scope of their own, so one failing account never stops the others. One user never has two runs at once: **Sync now** while a run is going answers `sync_busy` (409), and the worker leaves that user to the run in progress. All users share the one Google client and its quota, so a larger number does not raise Google's limits.
- **When it runs.** Every 15 minutes by default (`DAY_SYNC_POLL_MINUTES`, 1 to 1,440), because Google Tasks has no push. Calendar can notify DayByDay sooner: save the `DAY_SYNC_WEBHOOK` variable as the public HTTPS address `https://<mcp hostname>/api/planning/sync/notify` (see the [tunnel guide](cloudflare-tunnel.md#calendar-change-notifications)). DayByDay then opens a Calendar watch channel with a random secret token, keeps only a hash of it and renews the channel before it expires. A notification only brings the next run forward.
- **What is pushed.** Edits to linked tasks (title, notes, due date, completion, list), task list renames, edits to linked events and single occurrences, and the repeat rule of a series master. Every run also sends what Google does not hold yet (see **New records and deleted lists** below).
- **New records and deleted lists.** A task list, task or event that has no Google link (`local_only`, or `pending_push` with no Google ID) is created at Google by the next run, through the same queue, retry and conflict handling as an edit. A run creates lists first, then tasks (a task before its subtasks), then events (a series before its exceptions), so each record finds what it needs.
  - **Once only.** A record is created once. Before a pull, a record with no link that matches one Google holds (a list by name, a task by list, title, due date and parent, an event by its ID or by title and times) is linked to it, so a restore of an older backup or a lost answer never makes a second copy. A new event carries its own 32-character ID, so repeating a create that reached Google finds the event instead of adding another. Records you created before Google was connected are created by the first connected run, once.
  - **What waits.** A task waits until its list exists at Google, a subtask until its parent does, and an exception until its series does. A temporary failure retries with backoff. A refusal that will not change (Google rejects the record, or the list is gone) becomes a conflict with no Google copy: **Keep it and send it to Google again** tries the create once more at the next run, and **Delete it here too** removes the record here and keeps it in the history.
  - **A record deleted here before Google saw it** is never created.
  - **Not sent.** Priority, estimate, reminders, checklist items and attachments of a task have no place in Google Tasks and stay local. **Google Tasks has no repeat API**, so a repeating task is created as a plain task and keeps its repeat rule only here, and a pull never removes it. Attendees of an event are never sent, so no invitation is emailed. Descriptions are cut at 8,192 characters as for any push.
  - **Series.** An event created here carries its repeat rule. Editing the rule of a series, or its fields, writes the rule again from its parsed parts and only when it differs from what Google holds, so other lines such as `EXDATE` stay and a rule this app cannot parse is left as Google has it. A rule this app cannot parse is never sent in a new series: the record becomes a conflict. An occurrence changed or cancelled here is written to Google as an exception of its series, using the occurrence ID Google uses (the series ID, an underscore and the original start in UTC, or its date).
  - **Deleting a task list.** A list deleted here is deleted at Google after its tasks were pushed, and only for a list that is linked. Google deletes every task in a deleted list, so the run first asks Google how many tasks the list holds. If it holds any (a task added or kept there since), the list is **not** deleted: it becomes a conflict named `google_list_not_empty` with the number of tasks. **Bring the list back here** restores the list, and the next read brings its tasks in. **Delete it in Google too** deletes the list and the tasks it holds at the next run. A list that Google already deleted is settled without an error, and a list Google refuses to delete (its default list) becomes a conflict. A list that still has a task waiting to be pushed waits too.
- **Retry.** A temporary failure keeps the record in the queue with its attempt count and retries after 30 seconds, doubling up to 6 hours. The status shows how many records are retrying, the next try and the last error code. A disconnected account stops the run and records no error against any record.
- **Conflicts.** When a record changed here and in Google (the etag differs from the one saved at the last sync), or Google refuses an edit for good, the record becomes `conflict`, nothing is overwritten and both versions are kept. **Settings → Google → Google sync** shows them side by side with **Keep mine** and **Keep Google's**. Keeping yours pushes it over Google's version. Keeping Google's replaces the local record at the next run and writes a history step, so **Undo last change** restores your text. If Google deleted the record, or refused to create it, the choices are **Keep it and send it to Google again** and **Delete it here too**. A task list that Google still holds tasks in offers **Delete it in Google too** and **Bring the list back here**. The MCP tools `sync_conflicts` and `sync_resolve` do the same, and a resolution that names neither choice fails with `invalid_sync_resolution`.
- **Truncation.** Google accepts 8,192 characters of notes. A longer description is cut at that length (never inside a character), the full text stays local, the record is flagged `truncated` in the status and a later pull never replaces the full text with the short copy.
- **Restore.** After a [restore](../operations/recovery.md#restore-from-settings) every linked record is marked `pending_pull`, the queue, cursors and watch channels are cleared and Google is read again before anything is pushed. Tokens and watch secrets are never archived.

Verify with the [sync engine tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Planning/SyncEngineTests.cs) and the [create and delete tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Planning/SyncCreateTests.cs), which use an in-memory Google. No test here reached a real Google account.

## Use and limits

- Edits in the app change the local record only. They work offline from Google and never need a Google connection. The import and the schedule check are the only operations that call Google.

The subsections below describe how DayByDay talks to Google. They apply to the import, to the schedule check and to the legacy adapters. They no longer describe edits made in the app, where completing, editing, deleting, repeating and reminders are local operations with [history and undo](../architecture/README.md#planning-data).

- Tasks in **Calendar** load up to 100 lists and 50,000 tasks through the [task adapter](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTasks.cs). **Block time** drafts a separate event. Assigned tasks are read-only.
- **Calendar** uses the selected display time zone. The [calendar adapter](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleCalendar.cs) reads up to 62 days, 20 pages and 2,500 events per request. Special events, locked events and entries without confirmed organizer ownership are read-only. Google may notify guests when you edit or delete.
- Refresh after an external edit. If a [version check](https://developers.google.com/workspace/calendar/api/guides/version-resources) rejects a change, reopen the record and review it. After a timeout, check Google before retrying a creation to avoid duplicates.

### Schedule a task and set a deadline

Use **Simple** for the title, description, list and scheduled date. The scheduled date (`dueDate`) determines when Google displays the task. Select **Detailed** to change completion status, set a separate deadline or [create a subtask](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks/insert) under an eligible task in the same list. Existing tasks can show the parent, timestamps and related links when available.

The [Google Tasks API](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks) exposes scheduled dates without times. It does not expose a repeat rule or reliably identify repeating tasks. Use [Check schedules](#check-task-schedules) to inspect returned rules and **Open Google Tasks** to change repetition. Google rejects new deadlines on repeating tasks. An unchanged scheduled date stays out of the Google update to protect a time set at Google.

For example, schedule a task for 18 December and allow two more days to finish it. In the [HTTP API](../backend/README.md) or [MCP](mcp.md), use `"dueDate": "2026-12-18"` and `"deadline": "2026-12-20"`. Include the current `dueDate` when editing. A null scheduled date removes it. Omit an unchanged deadline and send `"clearDeadline": true` to remove one. Only supply `parentId` on creation.

### Find a missing repeat

The [Google Tasks REST resource](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks) has no repeat rule. [Google can display future repetitions](https://support.google.com/tasks/answer/12132599) before the [list request](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks/list) returns a separate open task. The [web interface](../frontend/README.md#find-a-future-task) combines the regular list with up to 62 days of scheduled dates. The [merge](../../apps/web/src/domains/planning/scheduled-items.ts) uses actual open occurrences with recognized task links. It never generates rows from a calculated next date. Completed occurrences stay in the history.

Check the account in **Settings → Google**, then use [Calendar → Filters → Task dates → All future](../frontend/README.md#find-a-future-task). Check the relevant day with [Check schedules](#check-task-schedules). If only a completed occurrence is available, confirm the schedule in Google Tasks before creating another reminder. DayByDay never generates tasks from past payments or turns them into calendar events automatically.

### Complete one task

Select the circle on the intended task. The [task adapter](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTasks.cs) reads that task in its original list, verifies the ID, current etag, scheduled date (including an absent date) and editability, then conditionally patches just `status`. Reopening follows the same checks. Google controls when another occurrence appears. Undo requires a fresh revision of the same task with the expected fields. It cannot advance to the next date.

The schedule service and the standard Tasks API have separate identifiers. A schedule result can offer completion only when a unique task link and scheduled date lead to a single editable Tasks record with the same title and status. The write uses the Tasks record and its own etag. Other results remain read-only. Never use deletion to mark a repeat done.

Both [task adapters](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleLink.cs) remove the navigation parameters `sa` and `authuser` from recognized Google Tasks links. For example, `https://tasks.google.com/task/example?sa=6` and `https://tasks.google.com/task/example?authuser=0` identify the same task. The task ID is case-sensitive. A different host, an extra path segment, another parameter or a fragment prevents this normalization. A matching title alone cannot authorize a write.

### Verify the next task before completing this day

Connect [task schedules](#check-task-schedules). Open an existing repeating task or find it in **Check schedules**. Check the next date and choose **Mark this day’s task as done**. The action requires an open, editable task with a title, a scheduled date, a unique match to the schedule and a repeat rule that yields a later date. Subtasks and tasks with a deadline are ineligible. To complete an editable task without checking the next date, use the [ordinary completion control](#complete-one-task).

For example, a weekly task scheduled for Friday, 18 December 2026 leads to Friday, 25 December, even if you finish it late. The [date calculation](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTaskRecurrence.cs) supports daily, weekly, monthly and yearly intervals. Weeks start on Monday. A missing day such as 31 February is skipped. A final date is inclusive. A total occurrence count cannot establish how many dates remain. A calculated date is only a suggestion until Google shows an open occurrence.

1. The [day command](../../dotnet/DayByDay.Planning.Business.TaskItem/Commands/CompleteGoogleTaskDay/CompleteGoogleTaskDayCommandHandler.cs) checks the selected list, task, version and date. One canonical task link must identify the open record in both the regular list and the schedule.
2. It asks Google for the next date, even for an unlimited series. The title, notes, rule, time and time zone must agree. Different links require a unique match on both days within the same [schedule list](https://developers.google.com/workspace/tasks/reference/mcp/tools_list/list_tasks). The schedule service exposes no guaranteed series ID. A matching title alone or a separate one-time task cannot confirm a repeat.
3. It rechecks the original Google Tasks record and sends a [conditional status change](https://developers.google.com/workspace/tasks/performance) to that ID only. Google [manages the next instance](https://support.google.com/tasks/answer/12132599). DayByDay never creates a copy in this operation.
4. It checks the returned ID, scheduled date and completed status. If the response is missing or inconclusive, DayByDay reads the original task once. Only the same record, date, link and title with completed status and a changed version can confirm that result. DayByDay never retries the write automatically.

### Review a day completion

- If the schedule cannot be verified, the command stops before sending a change. Choose **Check schedules → Refresh** to update both sources. Review the two dates. If the series has ended, use the circle on the intended task for [ordinary completion](#complete-one-task).
- If the task changed, close and reopen it to see the current version. A change elsewhere in the list can also change this task's version while its visible details stay the same. If Google refused the change, follow the permission or account guidance in the message.
- If a request went unanswered, check the original date under **Open Google Tasks**. A later task alone cannot confirm completion. Check the current status before trying again, even if the last read still showed it as open.
- Earlier releases could create an independent task before attempting completion. In **Check schedules**, choose the next date and compare the entries. A row marked **No repeat rule returned** beside a repeat with the same title and date may be an old copy. Review the links, list and notes in Google Tasks before removing anything. The update preserves both records. A local database backup cannot restore Google tasks.

### Plan recurring events

Choose an all-day date or timed start and end. **Detailed** includes location, visibility, free or busy status, colour and [reminders](https://developers.google.com/workspace/calendar/api/v3/reference/events/insert). Choose calendar defaults, no reminders or up to five email or pop-up reminders from the start time to four weeks before it. The event can show a guest count and a Google Meet link. Manage invitations and meeting details in Google Calendar.

When creating an event, repeat daily, weekly, monthly or yearly at intervals of 1 to 99. For multiple weekdays, include the weekday on which the event starts. Leave the series open, stop after 2 to 999 occurrences including the first, or select an inclusive final date. [Timed repetitions](https://developers.google.com/workspace/calendar/api/concepts/events-calendars) follow the event's time zone through daylight saving changes. All-day events use calendar dates and an exclusive end date.

For example, to meet every other Monday and Wednesday for six occurrences, start on a Monday and set `recurrence` to `weekly`, `recurrenceInterval` to `2`, `recurrenceDays` to `["MO", "WE"]` and `recurrenceCount` to `6`. Use `recurrenceUntil` in place of the count for a date limit.

Each [occurrence](https://developers.google.com/workspace/calendar/api/guides/recurringevents) has its own ID and shares a `seriesId` with related occurrences. Edit or delete by occurrence ID and latest etag. Google can apply an instance's [visibility change to the entire series](https://developers.google.com/workspace/calendar/api/v3/reference/events/insert), so DayByDay blocks visibility changes on repeating instances. Open Google Calendar to change visibility, repetition or the full series.

### Complete one event

Open the event for the intended day and choose **Mark this occurrence done**. The calendar adapter verifies the instance ID, its original start, organizer access and version, then conditionally sets a [private event property](https://developers.google.com/workspace/calendar/api/guides/extended-properties) named `dayByDayCompleted` to the selected ID. Single events use their own ID. Only an exact match counts as completed. The event stays on the calendar with its original time and availability. **Upcoming** omits it. Use the day or list view to reopen it and clear that property.

Google Calendar has no native DayByDay completion status. The marker belongs to the owner's calendar copy. An instance change can create an exception to the series. A series master or incomplete instance is ineligible for completion, editing and deletion.

## Troubleshooting

- **Google is not set up on this host.** The sign-in page shows this when `DAY_GOOGLE_CLIENT_ID` or `DAY_GOOGLE_CLIENT_SECRET` is missing. Run `./daybyday google configure` and `./daybyday up`. `./daybyday google configure` refuses a file that is not a Web application client with all required callbacks. A separate desktop client cannot configure the web connection.
- **`redirect_uri_mismatch`.** Check the exact protocol, hostname, port and path registered for this client. A root URL, Vite port, Docker address or additional trailing slash will fail.
- **Google could not connect.** Check the permitted Gmail address, test-user list, enabled APIs, requested permissions, client secret and system clock. Retry in the same browser. If the owner's address is refused with the right account, check `DAY_OWNER_EMAIL` and that the Google account is the one pinned at the first sign-in. For a damaged client follow [local recovery](../operations/recovery.md).
- **Tasks or events stop loading.** Reauthorize from Settings. With an External project in Testing, [these refresh tokens expire after seven days](https://developers.google.com/identity/protocols/oauth2#expiration). Verify outbound HTTPS connectivity and that `DAY_VAULT_KEY` has not changed (`google_reconnect`) if the issue persists.

## Optional read-only CLI diagnostics

The [integration CLI](../../dotnet/DayByDay.Tools.Integrations/Program.cs) uses a separate [Desktop app client](https://developers.google.com/identity/protocols/oauth2/native-app) and a temporary callback at `http://127.0.0.1:1461/`. It cannot configure the web connection or write events. Run either command from the repository root with the [pinned SDK](../../global.json) and a local browser.

```sh
dotnet run --project dotnet/DayByDay.Tools.Integrations -- google check
dotnet run --project dotnet/DayByDay.Tools.Integrations -- google read
```

The first command reports the calendar count. The second asks you to select a calendar and reports the number of records read into memory. Each invocation requires consent and discards the session on exit.

## Verify without a Google account

After a local Release build, run the synthetic checks from the repository root.

```sh
dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build --filter 'FullyQualifiedName~Google|FullyQualifiedName~SessionMiddlewareTests'
dotnet test tests/DayByDay.Tools.Test.Integrations -c Release --no-build --filter FullyQualifiedName~Google
```

The [connection tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/GoogleConnectionTests.cs) use synthetic signing keys and mocked Google responses. The [middleware checks](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/SessionMiddlewareTests.cs) cover navigation, CSRF and protected requests. The [schedule](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/GoogleTask/GoogleTaskOccurrencesTests.cs), [task](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/GoogleTask/GoogleTasksTests.cs), [calendar](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Calendar/GoogleCalendarTests.cs) and [browser](../../apps/web/tests/web.spec.ts) checks use sample records. A personal account still requires Google consent.
