# People and member accounts

DayByDay has one owner and can have members. The owner installs and runs it, sets up the Google client and Gmail notifications, and decides who else may sign in. A member signs in with their own Google account and gets their own questions, planning data, activity, assistant connections, Google connection, Gmail, OpenAI key and backups. Members cannot see each other's data or the owner's.

**Status: phases 1, 2 and 3 of 3.** Everything on this page is built and checked locally except where it says otherwise. Nothing has run against a second real Google account or a real OpenAI key yet (see [Not done yet](#not-done-yet)). New accounts are **open** by default, as the owner decided, but bounded: at most 25 members and 10 new accounts an hour, with a cap on what each member stores (see [Limits for open sign-up](#limits-for-open-sign-up)). `DAY_SIGNUP=0` closes sign-up. The [privacy statement](privacy.md) is shown before sign-in and in Settings.

## Who can do what

| Area                                                       | Owner | Member                                                  |
| ---------------------------------------------------------- | ----- | ------------------------------------------------------- |
| Questions, tags and their history                          | Yes   | Their own                                               |
| Tasks, events, lists and history (local Planning)          | Yes   | Their own                                               |
| Activity log                                               | Yes   | Their own                                               |
| Assistant connections (OAuth), approval and audit log      | Yes   | Their own, including Mail permissions for their mailbox |
| Google: connect, disconnect, import and two-way sync       | Yes   | Their own account, through the owner's Google client    |
| Google client, setup and the task schedule (occurrences)   | Yes   | No (`403 owner_only`)                                   |
| Gmail: read, send, manage, sorting settings, notifications | Yes   | Their own mailbox and settings                          |
| Pub/Sub topic, subscription and push service account       | Yes   | No: the owner's topic serves every mailbox              |
| OpenAI: Platform API key, model choice                     | Yes   | Their own                                               |
| OpenAI: signing in with the owner's ChatGPT plan           | Yes   | No (`403 owner_only`)                                   |
| Backups: create, upload, download, restore                 | Yes   | Their own archives                                      |
| MCP key (the static key) and the tunnel                    | Yes   | No (`403 owner_only`)                                   |
| People: list, disable, enable, remove                      | Yes   | No                                                      |
| Privacy statement                                          | Yes   | Yes                                                     |
| Remove their own account                                   | No    | Yes (`POST /api/account/removal`)                       |

The host decides this in one place, [LocalAccessMiddleware.MemberAllows](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs). It lists what a member may use, so a route added later is owner-only until someone decides otherwise. The static MCP key, the local script routes and the sync worker always act for the owner.

## Sign-in

1. Google verifies the person. The owner is the account that set the installation up (`owner-email`). Setup and every integration still accept only that account.
2. Unless `DAY_SIGNUP=0`, any other Google account with a verified email may sign in at the normal sign-in button and becomes a member, as long as the [limits](#limits-for-open-sign-up) allow it. With sign-up closed, an unknown person is refused and nothing is recorded. A full installation or a burst of new accounts refuses only newcomers: members who already exist sign in as before.
3. [UserDirectory](../../dotnet/DayByDay.Security.Business.Session/Users/UserDirectory.cs) maps the Google subject to a user ID in `security.users`. The owner keeps the fixed ID of [OwnerUser](../../dotnet/DayByDay.Security.Common.Domain/OwnerUser.cs). A second account never takes over an email another user already holds. A disabled member is refused.
4. The browser session stores the user ID next to its expiry. Each request reads it through [RequestUser](../../dotnet/DayByDay.Security.Business.Session/Users/RequestUser.cs), the per-request `ICurrentUser`. An assistant's OAuth token resolves to the user who approved it. Code outside a request acts for the owner.

## How data stays apart

- Every Knowledge row (`questions`, `tags`, `question_versions`) and every activity row has a `user_id` column. The migrations `UserScope` (Knowledge) and `ActivityScope` (Security) fill it with the owner's ID for existing rows. Tag names are unique for each user, not for the installation. Planning rows already had the column.
- `KnowledgeDbContext` and `SecurityDbContext` carry a `UserScope` and a global query filter on it. A request's context is scoped to the signed-in user. A context nobody scoped has the empty scope and sees nothing, so a missed scope fails closed. Writes take the user ID from the same scope, never from a request field.
- OAuth grants store the user. A member can approve Mail permissions, which reach only their own Gmail grant, and the access-token check refuses a disabled user.
- Rate limits count each signed-in browser user separately. The 600-a-minute web quota is per user. Public OAuth routes keep one shared quota.

## Manage people

**Settings → People** (owner only) lists everyone with when they joined and were last seen, how many member places are used and the hourly sign-up limit. **Disable** ends the member's browser sessions and closes their assistant connections at once, and refuses their next sign-in. **Enable** reverses it. **Remove** disables, runs one eraser per module and then deletes the user. The erasers delete the member's questions, tags and history, their activity, and their OAuth connections and tokens ([KnowledgeEraser](../../dotnet/DayByDay.Knowledge.Business.Question/Persistence/KnowledgeEraser.cs), [UserEraser](../../dotnet/DayByDay.Security.Business.Session/Users/UserEraser.cs)). A module that stores user data adds an `IUserDataEraser`, so features never reference each other. The owner cannot be disabled or removed.

REST: `GET /api/users`, `POST /api/users/{id}/disabled?value=true|false` and `DELETE /api/users/{id}`. All three answer `403 owner_only` to a member.

## Limits for open sign-up

Open sign-up lets any Google account fill the owner's disk and rate limits, so each limit below has a default. **0 removes a limit.** A malformed or negative value keeps the default, so a typo never removes a limit. The owner is never limited. Compose passes each variable through. A limit counts what exists now: a member over a limit can still read, edit and delete, and only creating more is refused. Deleting records frees places at once.

| Variable               | Default | What it limits                                                   | Refusal                                   |
| ---------------------- | ------- | ---------------------------------------------------------------- | ----------------------------------------- |
| `DAY_SIGNUP`           | on      | `0` closes sign-up to everyone but existing members              | Unknown person is refused, nothing stored |
| `DAY_MAX_MEMBERS`      | 25      | Member accounts (the owner is not counted, disabled members are) | `signup_full` (403)                       |
| `DAY_SIGNUPS_PER_HOUR` | 10      | Accounts created in the last hour that still exist               | `signup_limited` (429)                    |
| `DAY_MEMBER_QUESTIONS` | 10,000  | Questions for each member                                        | `question_limit` (409)                    |
| `DAY_MEMBER_TASKS`     | 20,000  | Tasks that are not deleted, for each member                      | `task_limit` (409)                        |
| `DAY_MEMBER_EVENTS`    | 20,000  | Events that are not deleted and not repeat occurrences           | `event_limit` (409)                       |
| `DAY_MEMBER_BACKUPS`   | 10      | Stored archives for each member (the owner keeps the 100 limit)  | `backup_limit` (409)                      |

- **Where.** [UserOptions](../../dotnet/DayByDay.Security.Business.Session/Users/UserOptions.cs) reads the sign-up variables and [MemberLimits](../../dotnet/DayByDay.Security.Common.Domain/MemberLimits.cs) the rest. [UserDirectory](../../dotnet/DayByDay.Security.Business.Session/Users/UserDirectory.cs) checks both sign-up limits inside a transaction that holds an advisory lock, so two people signing in at once cannot both take the last place. Questions are counted under their write lock in `CreateQuestionCommandHandler`, tasks and events in `TaskWrites.Create` and `EventWrites.Create`, and archives in `BackupFiles.Save`.
- **What the person sees.** The sign-in page says "This installation has reached its limit of members" or "Too many new accounts were created recently", and the callback URL carries only a `google=full` or `google=limited` marker that the page removes. Other limits come back as the error codes above.
- **Not counted.** A Google import or sync, a restore and a duplicate made by completing a repeating task do not count against these caps, and there is no byte quota. Archives are still bounded to 32 MiB each, so a full member holds at most 10 of them.
- **Request rates.** Each signed-in user has their own web quota of 600 requests a minute, the sign-in routes share 30 a minute and the public OAuth routes share 120 a minute. These quotas count requests, not people, so they do not replace the limits above.
- **Decision.** Sign-up stays open by default, as the owner chose, because the limits above bound the damage. An owner who does not want strangers closes it with `DAY_SIGNUP=0` and lists members on **People**.

## Google, Gmail and sync for a member

- **Connect.** A member opens **Settings → Google** and chooses **Connect Google**. The consent page asks for Tasks, Calendar and the same optional Gmail permissions the owner sees. The member must consent with the account they signed in with. A different account is refused (`google_consent_invalid`), so nobody can attach someone else's mailbox. The Google client ID and secret stay the owner's. A member cannot change them, use the task schedule consent or run setup (`403 owner_only`).
- **Storage.** The member's refresh token is encrypted with AES-256-GCM in `security.google_grants`, one row for each user ([GoogleGrantVault](../../dotnet/DayByDay.Security.Business.Session/Users/GoogleGrantVault.cs)). The user ID is the associated data, so a payload copied to another row does not decrypt. The key is `user-grants.key` in `DAY_HOME/google` (mode `0600`, made on first use). It is not in the database, so a PostgreSQL dump alone cannot open a grant. A restored dump on a machine without that key makes every member's Google answer `google_reconnect` until they connect again. The owner's own grant stays in its private files as before.
- **Access tokens.** [MemberCalendarCredentials](../../dotnet/DayByDay.Api.Host/Configuration/MemberCalendarCredentials.cs) refreshes each member's token against the owner's client and caches it for each user. [UserCalendarCredentials](../../dotnet/DayByDay.Api.Host/Configuration/UserCalendarCredentials.cs) and [UserMailCredentials](../../dotnet/DayByDay.Api.Host/Configuration/UserMailCredentials.cs) pick the owner's grant or the member's for each request, so Tasks, Calendar and Gmail never borrow another user's token. A user with no grant gets `google_reconnect` (Google) or `gmail_disconnected` (Gmail). The status pages show them as not connected.
- **Sync worker.** [SyncWorker](../../dotnet/DayByDay.Api.Host/Sync/SyncWorker.cs) runs the owner first and then each member who has a grant, each in its own scope that acts as that user ([ActingUser](../../dotnet/DayByDay.Security.Business.Session/Users/ActingUser.cs)). A failure for one user is logged and does not stop the rest. Queues, cursors and channels are keyed by user already. Disconnecting removes only that member's grant.
- **Gmail files.** Mail state is a private folder for each member under `DAY_HOME/google/users/<id>` with the same `gmail.json` and `notifications.json` as the owner's ([MailFolders](../../dotnet/DayByDay.Mail.Business.Message/Sync/MailFolders.cs)). A member's sorting choice, task list, time zone, watch cursor, reviewed message IDs and notifications are theirs alone. A store that cannot be made is reported as unavailable. It never falls back to the owner's files.
- **Gmail notifications.** One Pub/Sub topic, push subscription and service account serve the whole installation. The owner sets them in **Settings → Mail** and a member never sees them. A member chooses their sorting settings and starts notifications with their own grant. Gmail then publishes their mailbox to the same topic. The push endpoint verifies the Google token against the owner's settings, reads the mailbox address from the message and finds the owner or the member whose watch names it ([MailMailboxes](../../dotnet/DayByDay.Mail.Business.Message/Sync/MailMailboxes.cs)). It then syncs in a scope that acts as that user, so their grant, OpenAI key, task list and activity are used. A notice for an address nobody watches is acknowledged without work. One sync runs at a time for the whole installation, so a busy host answers `mail_sync_busy` (503) and Pub/Sub retries.

## OpenAI for a member

A member brings their own OpenAI Platform API key, billed to them. Their key and model choice live in a private folder under `DAY_HOME/openai/users/<id>` ([OpenAiFiles](../../dotnet/DayByDay.Assistant.Business.OpenAi/Storage/OpenAiFiles.cs)). Signing in with ChatGPT stays the owner's, because it uses the owner's plan through a loopback callback on this computer. A member's request to connect, disconnect, pick or list ChatGPT answers `owner_only` (403), their status never shows the owner's sign-in, and their default connection is the API key. A member with no key gets `openai_key_required`.

## Backups

A backup covers the signed-in user's records, which for the owner means the owner's. Planning rows are selected by user as well, so an owner's backup never carries a member's tasks and a restore never deletes them. An archive whose planning rows name another user is refused with `invalid_backup`. The archive format is unchanged (version 4) and carries no user ID. Restore replaces only the restoring user's Knowledge, activity and planning rows, so everyone else's data survives.

Each user has their own archive folder. The owner's stay directly in `DAY_HOME/backups`. A member's live in `DAY_HOME/backups/users/<id>` ([BackupFolders](../../dotnet/DayByDay.Operations.Business.Backup/Persistence/BackupFolders.cs)), so nobody lists, downloads or restores another person's archive, and an ID from another user answers `backup_missing` (404). The 100-archive limit applies to each user. A member's archive carries their sorting choices and OpenAI model choice but never a key or a Google grant. Restoring holds the same installation-wide gate as before: it waits until no request is running (`backup_busy`).

## Removal

A member removes their own account in **Settings → Privacy → Remove my account** by typing their own email (`POST /api/account/removal` with `{"confirmation": "<email>"}`, case and surrounding spaces ignored). A wrong email answers `invalid_confirmation` (422) and the owner answers `owner_cannot_be_changed` (409). It runs the same removal as the owner's **Remove**, then signs the member out. The hourly sign-up count only sees accounts that still exist, so a person who removes their account and joins again does not use up the hour (see the [review list](../future/README.md#review-list-limits-and-items-to-revisit)).

**Remove** also runs the Phase 2 erasers: [MailEraser](../../dotnet/DayByDay.Mail.Business.Message/Sync/MailEraser.cs) (mail state and notifications), [OpenAiEraser](../../dotnet/DayByDay.Assistant.Business.OpenAi/Storage/OpenAiEraser.cs) (key and choice), [BackupEraser](../../dotnet/DayByDay.Operations.Business.Backup/Persistence/BackupEraser.cs) (archives, including safety copies) and the Security eraser, which now also deletes the member's `google_grants` row. Nothing is revoked at Google or OpenAI. A member who wants that done removes DayByDay's access in their own Google or OpenAI account.

## Not done yet

The full list, with what to do about each item, is the [review list](../future/README.md#review-list-limits-and-items-to-revisit). The main points:

- **Not checked live:** sign-in and consent with a second real Google account, Gmail notifications for a second mailbox through Pub/Sub, a real member OpenAI key, a restored dump on a second machine and the sign-up limits against real traffic. All of it runs against fakes in the tests.
- **Known limits.** One Gmail sync runs at a time for the whole installation. The sync worker runs the owner and then each member in turn on its 30-second tick. A member cannot use the task schedule (occurrences) consent or choose a Google account other than the one they signed in with. The owner can read member data on the host. OpenAI keys are private files without encryption. The sign-up limits are global, not per address.
- **Not covered by a test:** capturing and restoring with a second user's planning rows present in the same database.
