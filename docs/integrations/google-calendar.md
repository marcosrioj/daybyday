# Read Google Calendar

The .NET CLI runs on your Linux or macOS host for one session. The local app remains disconnected. Contract tests use synthetic responses without a Google account.

## Register a desktop app

1. Install the SDK specified in [global.json](../../global.json) and open a terminal at the repository root. The default browser must run on the same computer. Check for `/usr/bin/xdg-open` on Linux or `/usr/bin/open` on macOS.
2. In the [Google Cloud Console](https://console.cloud.google.com/), choose a dedicated personal project. Enable **Google Calendar API** under **APIs & Services → Library**. In **Google Auth Platform → Branding**, enter DayByDay and a support email address.
3. For a personal account, set **Audience** to **External**, keep the app in **Testing** and add only your account to **Test users**. Under **Data Access**, select both [read-only scopes](https://developers.google.com/workspace/calendar/api/auth) in the table. Google grants access at the account level. The CLI limits event reads to the calendar you select.
4. Under **Clients → Create client**, choose **Desktop app**. Record the client ID and save the client secret in a password manager if issued. The [desktop OAuth flow](https://developers.google.com/identity/protocols/oauth2/native-app) uses `http://127.0.0.1:1461/` on both operating systems. A desktop client requires no JavaScript origin. Keep the callback port unpublished in Docker.

| Scope                                                            | Purpose                                |
| ---------------------------------------------------------------- | -------------------------------------- |
| `https://www.googleapis.com/auth/calendar.calendarlist.readonly` | List available calendars               |
| `https://www.googleapis.com/auth/calendar.events.readonly`       | Read events from the selected calendar |

## Check access and read events

Run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- google check`. Enter the client ID and supply the client secret at the hidden prompt only if the registration requires it. Confirm the account and permissions in the browser. Enter your Google password only on Google's site. The temporary listener validates the state and exchanges the code using PKCE. Expect a calendar count in the terminal.

Run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- google read` to read events. Authorize again and choose a calendar by number. The terminal displays provider names as escaped text and reports the number of records. Notes, descriptions and attendees stay hidden. Closing the process discards the session and the data.

## Limits, troubleshooting and revocation

The adapter collects all pages before returning a new source snapshot. It preserves the series and each exception's original start. During [incremental synchronization](https://developers.google.com/workspace/calendar/api/guides/sync), the cursor advances only after the final page. HTTP 410 causes the adapter to discard the remote snapshot for that calendar and restart once. Local edits stay separate. The test `GoogleReplacesOnlyRemoteSnapshotAfterGoneAndPaginates` covers this contract. The CLI performs an initial read. Encrypted cursor storage, continuous polling, visual comparison and approved writes are pending.

- For `callback_unavailable`, check port 1461 and stop only recognized processes. For `consent_denied` or `scope_missing`, check the test user and both scopes. For an invalid client, check the desktop client type and secret before retrying.
- To revoke access, find DayByDay in [Google Account connections](https://myaccount.google.com/connections), open its details and remove access. Delete the client in the console to end the registration.
- Run `dotnet test tests/DayByDay.Tools.Test.Integrations -c Release` for tests without provider network access. Live sign-in, consent and event reads still require an authorized test account.
