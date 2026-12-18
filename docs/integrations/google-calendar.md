# Connect Google Tasks and Google Calendar

Connect one Google account from **Settings → Integrations → Google Tasks and Calendar** on the host computer. DayByDay reads your Google task lists and primary calendar. Creating, changing or deleting a task or event changes the corresponding record at Google. Use a test account for a rehearsal.

The web application needs internet access for these operations. It does not upload older local items, fall back to the local database or queue offline edits. [DayByDay backups](../operations/recovery.md) cannot recover Google records or restore the Google connection.

## Configure Google Cloud

1. In the [Google Cloud console](https://console.cloud.google.com/), select a dedicated project. Under **APIs & Services → Library**, [enable](https://developers.google.com/workspace/guides/enable-apis) both **Google Calendar API** and **Google Tasks API**.
2. In **Google Auth Platform**, [configure consent](https://developers.google.com/workspace/guides/configure-oauth-consent). Enter DayByDay and your support email under **Branding**. For a personal test project, choose **External** under **Audience**, keep the publishing status at **Testing** and add your Google account under **Test users**.
3. Under **Data Access**, add both scopes below. Review what Google grants before consenting.
4. Under **Clients → Create client**, choose [Web application](https://developers.google.com/workspace/guides/create-credentials). Add exactly `https://localhost:7443/` under **Authorized redirect URIs**, including the final slash. The server exchanges the code, so no JavaScript origin is needed. A tunnel hostname, Docker IP, Vite port or desktop OAuth client will not match this redirect.
5. Save the client ID and client secret in a private password manager. Keep any downloaded credential file outside the repository. Never send a client secret, authorization code, return URL or token in chat, screenshots, logs or issue reports.

| Scope                                                   | Permission and DayByDay use                                                                                                                                                                             |
| ------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `https://www.googleapis.com/auth/tasks`                 | [Google Tasks](https://developers.google.com/workspace/tasks/auth) permits reading and managing all tasks. DayByDay lists task lists and reads, creates, updates, completes, reopens and deletes tasks. |
| `https://www.googleapis.com/auth/calendar.events.owned` | [Google Calendar](https://developers.google.com/workspace/calendar/api/auth) permits reading and changing events on calendars you own. DayByDay addresses only `primary`.                               |

## Connect from Settings

1. Start the [installed release](../operations/README.md#daily-operation), [trust local HTTPS](../operations/README.md#trust-https) and unlock [DayByDay](https://localhost:7443/). Use the same browser tab throughout. The [Vite demo](../frontend/README.md#debug-the-frontend) uses sample data.
2. Go to **Settings → Integrations**. Under **Connect your Google account**, enter **Client ID** and **Client secret**. Select **Connect Google**. Enter your Google password only on Google's site.
3. Choose the intended account, review the requested access and grant both permissions. Google returns you to the local site. A locked vault, a different session or an expired sign-in attempt requires starting again.
4. Under **Google Tasks and Calendar**, choose **Refresh connection**. Check for **Connected** and verify an existing task and event. For a write test, use disposable records in an authorized test account. Confirm the results in Google Tasks and Calendar before testing deletion.

The [authorization service](../../dotnet/DayByDay.Api.Host/Configuration/GoogleConnection.cs) requests [offline access](https://developers.google.com/identity/protocols/oauth2/web-server) so the host can renew short-lived access tokens. The S256 PKCE verifier and single-use state are bound to the initiating session and expire after four minutes. The [browser](../../apps/web/src/platform/google.ts) clears the return query before exchanging the code through the local API.

The host encrypts the client credentials and refresh token with its machine key. It writes one owner-only file under `DAY_HOME/google`, mounted at `/run/google` in the app container. Keep both that directory and the machine configuration private. The browser does not receive Google access or refresh tokens.

## Use and limits

- **Tasks** lets you choose a list when creating a task. Create a list in Google Tasks if you have none. A [Google task date](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks) has no time of day. Use **Block time** to prepare a separate calendar event. Assigned tasks are read-only in DayByDay. The [task adapter](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTasks.cs) limits a load to 100 lists and 5,000 tasks.
- **Calendar** uses the selected display time zone. For an all-day event, leave the time blank. Choose **Save to Google Calendar** to write the event. The [calendar adapter](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleCalendar.cs) reads up to 62 days per request, 20 pages and 2,500 events. Choose a shorter view if the range is too large.
- Google [expands recurring events](https://developers.google.com/workspace/calendar/api/guides/recurringevents) into occurrences. Edits and deletions affect the selected occurrence. Use Google Calendar for a series-wide change. Locked and special events and events organized by someone else are read-only in DayByDay. Google may notify guests of changes.
- Open views refresh periodically. Refresh manually after an external edit. If another client changed a record, the [version check](https://developers.google.com/workspace/calendar/api/guides/version-resources) can reject the save. Refresh, reopen and review the current record before applying changes again. After a timeout, check Google before retrying a creation to avoid duplicates.

## Reconnect or disconnect

- For `redirect_uri_mismatch`, check the **Web application** client and exact local redirect. For denied consent, verify the test user, enabled APIs, client secret and both scopes. If consent takes too long, unlock the vault and start again.
- If **Check connection** appears, use **Refresh connection**. If access expired or was revoked, connect again. In an **External** project in **Testing**, Google [expires these refresh tokens after seven days](https://developers.google.com/identity/protocols/oauth2#expiration).
- Choose **Disconnect Google** locally and confirm to remove the saved authorization. Google retains your records. To revoke access at Google too, remove DayByDay from [Google Account connections](https://myaccount.google.com/connections). Reconnect after restoring an installation without its authorization file.

## Optional read-only CLI diagnostics

The [integration CLI](../../dotnet/DayByDay.Tools.Integrations/Program.cs) uses a separate [Desktop app client](https://developers.google.com/identity/protocols/oauth2/native-app), a temporary callback at `http://127.0.0.1:1461/` and the read-only scopes `calendar.calendarlist.readonly` and `calendar.events.readonly` under `https://www.googleapis.com/auth/`. It cannot configure the web connection or write events. Run either command on the host with the [pinned SDK](../../global.json) and a local browser.

```sh
dotnet run --project dotnet/DayByDay.Tools.Integrations -- google check
dotnet run --project dotnet/DayByDay.Tools.Integrations -- google read
```

Enter the desktop client ID and its secret if issued. The first command reports the calendar count. The second asks you to select a calendar and reports the number of records read into memory. Each invocation requires consent and discards the session on exit.

## Verify without a Google account

After [restoring and building locally](../execution-guide.md#local-checks), run the synthetic tests from the repository root.

```sh
dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build --filter FullyQualifiedName~Google
dotnet test tests/DayByDay.Tools.Test.Integrations -c Release --no-build --filter FullyQualifiedName~Google
```

The [connection tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/GoogleConnectionTests.cs) exercise consent, replay prevention, encrypted storage and disconnect. The [task](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/GoogleTask/GoogleTasksTests.cs), [calendar](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Calendar/GoogleCalendarTests.cs) and [browser](../../apps/web/tests/web.spec.ts) tests use synthetic records. See the [verification record](../verification.md) for completed runs. These checks cannot establish that a personal account has granted access.
