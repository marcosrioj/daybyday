# Read iCloud Calendar

The CalDAV adapter runs only in the .NET CLI on the host. The local app stays disconnected. Automated tests use synthetic XML and iCalendar data.

## Connect for a test

1. Install the SDK specified in [global.json](../../global.json). Open an interactive terminal at the repository root on Linux or macOS. Confirm that iCloud Calendar is already active on your account.
2. Sign in directly at [account.apple.com](https://account.apple.com/). With two-factor authentication enabled, open **Sign-In and Security → App-Specific Passwords** and generate a password labelled DayByDay. See [Apple's instructions](https://support.apple.com/en-ca/102654). The credential may authorize other iCloud operations. The client limits its use to CalDAV queries.
3. Run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- icloud check`. Enter your email and the **app-specific password**, including hyphens, at the hidden prompts. Never enter your main password. The process sends Basic authentication over TLS only to `caldav.icloud.com` and partition hosts such as `p01-caldav.icloud.com` with one to four digits after the `p`. The CLI has no client ID, callback, OAuth or write operation.
4. Wait for the calendar count. To read one calendar, run `dotnet run --project dotnet/DayByDay.Tools.Integrations -- icloud read` and choose by number. The CLI reports only the record count. Exiting discards the credentials and leaves no connected account.
5. To revoke access at Apple, remove the DayByDay password under **App-Specific Passwords**. Changing the main password also revokes these credentials. Generate another one only if you want to test again.

## What to verify

The client requests the principal, calendar collection and calendars with `PROPFIND`. A `REPORT` returns resource ETags and content according to [CalDAV](https://www.rfc-editor.org/info/rfc4791/). Reads require TLS, an allowed host and an HTTP 207 XML response of at most 4 MiB. The client blocks DTDs, external entities and automatic HTTP redirects. It does not follow URLs embedded in events. Keys distinguish the calendar, UID and RECURRENCE-ID. Series stay in their original format. General recurrence expansion, persistent caching, writes with If-Match and invitation review are unavailable. The adapter assumes no universal sync token.

For `authorization_required`, check the email address and app-specific password. For `untrusted_destination` or `invalid_caldav`, stop and verify the host and protocol with the provider. Keep TLS enabled. Real partition connectivity and account-specific redirect behaviour still need a manual test. Run `dotnet test tests/DayByDay.Tools.Test.Integrations -c Release` to verify rejection of malicious origins and XML external entities, and the handling of individual recurrence exceptions.
