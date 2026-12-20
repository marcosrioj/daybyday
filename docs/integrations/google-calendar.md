# Connect Google Tasks and Google Calendar

DayByDay opens on [local HTTPS](https://localhost:7443/) without a login. Connecting Google is optional. To read or change tasks and events, open **Settings → Google** and authorize the Gmail account selected during installation. Your records stay in Google Tasks and the primary Google Calendar.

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

The standard sign-in also requests three optional Gmail scopes. For [Gmail features](gmail.md#allow-gmail), enable the Gmail API and add the scopes under **Data Access**. DayByDay needs both `https://www.googleapis.com/auth/gmail.send` and `https://www.googleapis.com/auth/gmail.readonly` to send and read mail. Add `https://www.googleapis.com/auth/gmail.modify` for drafts, labels, read status, stars, archive and Trash. You can decline Gmail access and still connect Tasks and Calendar. The separate [task schedule grant](#check-task-schedules) requests no Gmail permissions.

## Create a web client

1. In **Google Auth Platform → Clients → Create Client**, select **Web application** and give it a name such as DayByDay. See [Create OAuth credentials](https://developers.google.com/workspace/guides/create-credentials).
2. Under **Authorized redirect URIs → Add URI**, register exactly the callback below, with no trailing slash. Leave **Authorized JavaScript origins** empty. The local server handles the exchange.

   `https://localhost:7443/api/session/google/callback`

3. Click **Create** and download the client JSON immediately. Google's [web server OAuth guide](https://developers.google.com/identity/protocols/oauth2/web-server) explains why the secret is available only at creation. Store the file privately outside the repository. If you lost the file, create a new web client with the same callback and import its JSON.

## Connect from Settings

1. On the host computer, open [https://localhost:7443/](https://localhost:7443/) with local HTTPS trusted. Use the installed release. The development demo uses sample data.
2. Open **Settings → Google**. Under **Web application client JSON**, select the downloaded JSON. When a client is already saved, select **Use a different Google Cloud client** only if you intend to replace it. The [browser](../../apps/web/src/platform/google.ts) extracts the client ID and secret for the local server.
3. Select **Sign in with Google**. Choose the configured Gmail account using its primary spelling, including any dots. Review and grant both planning permissions. The Gmail permissions are optional. Enter your Google password only at Google.
4. Finish in the same browser within five minutes. After Google redirects you to Settings, check that **Connected** displays the correct address. This status confirms a saved grant. Check a task and an event in the app to verify live access.
5. For a write rehearsal, use disposable records in an authorized test account. Confirm each change at Google before testing deletion.

The [connection service](../../dotnet/DayByDay.Api.Host/Configuration/GoogleConnection.cs) uses a single-use state, S256 PKCE, a nonce and a short-lived browser cookie. The [identity verifier](../../dotnet/DayByDay.Api.Host/Configuration/GoogleIdentity.cs) checks the [Google signature and claims](https://developers.google.com/identity/gsi/web/guides/verify-google-id-token), including issuer, audience, expiry, subject, nonce and verified email. Only the configured account can supply the Google connection. These checks do not restrict access to the local interface.

### Optional terminal setup

For a new installation, the first command selects the Gmail account permitted to connect. Replace the example address with your exact Gmail address. Skip this command if DayByDay is already installed.

```sh
./setup.sh --owner owner@gmail.com
```

To import the client from a private terminal instead of selecting the file in Settings, run this from the project root. Substitute the path of the downloaded Web application JSON outside the repository.

```sh
./daybyday google configure --client "$HOME/Downloads/client_secret.json"
```

The [installer](../../devops/local/docker/cli.py) checks the callback and saves the client. Reload the page, then finish authorization under **Settings → Google**. A restart is unnecessary.

## Check task schedules

The standard Google Tasks connection works on its own. To read scheduled occurrences and available repeat rules, configure the optional [Google Tasks MCP service](https://developers.google.com/workspace/tasks/guides/configure-mcp-server). This outbound connection is independent of the [DayByDay MCP endpoint](mcp.md). It requires no tunnel or DayByDay access key.

1. Connect Tasks and Calendar first. Enable the **Google Tasks MCP API** (`tasksmcp.googleapis.com`) in Google Cloud. Under **Data Access**, add `https://www.googleapis.com/auth/tasks.readonly` alongside the identity and email scopes.
2. Create a separate OAuth **Web application** client. Select **Use this client for an AI-powered agent**. Register the same redirect URI, `https://localhost:7443/api/session/google/callback`. Keep the original client for standard Tasks and Calendar access.
3. In **Settings → Google → Task schedules and repeats**, select the second file under **Task schedules client JSON**. Sign in with the same Google account. The host checks the verified subject against the original connection and rejects a reused client or broader scope.
4. Choose **Check schedules** in **Today → Future tasks** or **Tasks**. Set the first date and a window of 1, 7, 30 or 62 days. **Today** selects only the current day. The search filters these results across lists, including completed tasks.

The [schedule reader](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTaskOccurrences.cs) calls only [list_tasks](https://developers.google.com/workspace/tasks/reference/mcp/tools_list/list_tasks). It requests scheduled dates, skips deleted tasks and reads at most 50 pages of 100 records. The [repeat description](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTaskRecurrence.cs) describes a returned rule. An absent rule is inconclusive. If Google requires additional interactive approval, check the record directly in Google Tasks. No approval is submitted automatically.

## Disconnect and protect credentials

Choose **Settings → Google → Disconnect Google** and confirm. This removes both local refresh grants, including optional schedule and Gmail access. Stop [Gmail notifications](gmail.md#receive-new-email) first. The client configuration remains available for reconnection. Existing Google tasks and events stay at Google. [MCP clients](mcp.md) lose Google access for subsequent requests. Closing a tab leaves the provider connected.

The host stores the permitted address in `DAY_HOME/app/owner-email`. The [grant store](../../dotnet/DayByDay.Api.Host/Configuration/GoogleGrantStore.cs) uses `DAY_HOME/google/google-client.json` for the client and `DAY_HOME/google/google-refresh.json` for the refresh token and account identifiers. Docker mounts this private folder at `/run/google`. Optional schedule access uses separate `google-occurrences-client.json` and `google-occurrences-refresh.json` files in that folder. The refresh grant records its granted scopes, and `gmail.json` holds mail settings without message content. **All credential files contain plaintext secrets.** Keep their permissions at `0600` and the directory at `0700`. Use disk encryption, keep the files out of cloud sync and never share a client JSON, callback URL, authorization code or token.

To revoke access at Google, remove DayByDay from [Google Account connections](https://myaccount.google.com/connections). On suspected exposure, follow the [security guide](../security/README.md).

## Use and limits

- The app reads and writes directly at Google. Changes require internet access. It does not queue offline edits.
- **Tasks** loads up to 100 lists and 5,000 tasks through the [task adapter](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTasks.cs). **Block time** drafts a separate event. Assigned tasks are read-only.
- **Calendar** uses the selected display time zone. The [calendar adapter](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleCalendar.cs) reads up to 62 days, 20 pages and 2,500 events per request. Special events, locked events and entries without confirmed organizer ownership are read-only. Google may notify guests when you edit or delete.
- Refresh after an external edit. If a [version check](https://developers.google.com/workspace/calendar/api/guides/version-resources) rejects a change, reopen the record and review it. After a timeout, check Google before retrying a creation to avoid duplicates.

### Schedule a task and set a deadline

Use **Simple** for the title, description, list and scheduled date. The scheduled date (`dueDate`) determines when Google displays the task. Select **Detailed** to change completion status, set a separate deadline or [create a subtask](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks/insert) under an eligible task in the same list. Existing tasks can show the parent, timestamps and related links when available.

The [Google Tasks API](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks) exposes scheduled dates without times. It does not expose a repeat rule or reliably identify repeating tasks. Use [Check schedules](#check-task-schedules) to inspect returned rules and **Open Google Tasks** to change repetition. Google rejects new deadlines on repeating tasks. An unchanged scheduled date stays out of the Google update to protect a time set at Google.

For example, schedule a task for 18 December and allow two more days to finish it. In the [HTTP API](../backend/README.md) or [MCP](mcp.md), use `"dueDate": "2026-12-18"` and `"deadline": "2026-12-20"`. Include the current `dueDate` when editing. A null scheduled date removes it. Omit an unchanged deadline and send `"clearDeadline": true` to remove one. Only supply `parentId` on creation.

### Find a missing repeat

The [Google Tasks REST resource](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks) has no repeat rule. [Google can display future repetitions](https://support.google.com/tasks/answer/12132599) before the [list request](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks/list) returns a separate open task. The [web interface](../frontend/README.md#find-a-future-task) combines the regular list with up to 62 days of scheduled dates. The [merge](../../apps/web/src/domains/planning/scheduled-items.ts) uses actual open occurrences with recognized task links. It never generates rows from a calculated next date. Completed occurrences stay in the history.

Check the account in **Settings → Google**, then use [Tasks → All future](../frontend/README.md#find-a-future-task). Check the relevant day with [Check schedules](#check-task-schedules). If only a completed occurrence is available, confirm the schedule in Google Tasks before creating another reminder. DayByDay never generates tasks from past payments or turns them into calendar events automatically.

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

- **Invalid client file.** Confirm the JSON came from a Web application client with the registered local callback. A separate desktop client cannot configure the web connection.
- **`redirect_uri_mismatch`.** Check the exact protocol, hostname, port and path registered for this client. A root URL, tunnel hostname, Vite port, Docker address or additional trailing slash will fail.
- **Google could not connect.** Check the permitted Gmail address, test-user list, enabled APIs, requested permissions, client secret and system clock. Start again in one tab. A new authorization attempt replaces the previous one.
- **Tasks or events stop loading.** Reauthorize from Settings. With an External project in Testing, [these refresh tokens expire after seven days](https://developers.google.com/identity/protocols/oauth2#expiration). Verify outbound HTTPS connectivity and the private file permissions if the issue persists.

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
