# People and member accounts

DayByDay has one owner and can have members. The owner installs and runs it, connects Google, Mail and OpenAI, and decides who else may sign in. A member signs in with their own Google account and gets their own questions, planning data, activity and assistant connections. Members cannot see each other's data or the owner's.

**Status: phase 1 of 3.** Everything on this page is built and checked locally except where it says otherwise. New accounts are **open** by default, as the owner decided. `DAY_SIGNUP=0` closes them. Mail, OpenAI, backups and Google sync stay with the owner until phase 2, so members cannot reach them.

## Who can do what

| Area                                                   | Owner | Member                              |
| ------------------------------------------------------ | ----- | ----------------------------------- |
| Questions, tags and their history                      | Yes   | Their own                           |
| Tasks, events, lists and history (local Planning)      | Yes   | Their own                           |
| Activity log                                           | Yes   | Their own                           |
| Assistant connections (OAuth), approval and audit log  | Yes   | Their own, without Mail permissions |
| Google settings, Gmail, OpenAI, backups, MCP key, sync | Yes   | No (`403 owner_only`)               |
| People: list, disable, enable, remove                  | Yes   | No                                  |

The host decides this in one place, [LocalAccessMiddleware.MemberAllows](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs). It lists what a member may use, so a route added later is owner-only until someone decides otherwise. The static MCP key, the local script routes and the sync worker always act for the owner.

## Sign-in

1. Google verifies the person. The owner is the account that set the installation up (`owner-email`). Setup and every integration still accept only that account.
2. Unless `DAY_SIGNUP=0`, any other Google account with a verified email may sign in at the normal sign-in button and becomes a member. With it closed, an unknown person is refused and nothing is recorded.
3. [UserDirectory](../../dotnet/DayByDay.Security.Business.Session/Users/UserDirectory.cs) maps the Google subject to a user ID in `security.users`. The owner keeps the fixed ID of [OwnerUser](../../dotnet/DayByDay.Security.Common.Domain/OwnerUser.cs). A second account never takes over an email another user already holds. A disabled member is refused.
4. The browser session stores the user ID next to its expiry. Each request reads it through [RequestUser](../../dotnet/DayByDay.Security.Business.Session/Users/RequestUser.cs), the per-request `ICurrentUser`. An assistant's OAuth token resolves to the user who approved it. Code outside a request acts for the owner.

## How data stays apart

- Every Knowledge row (`questions`, `tags`, `question_versions`) and every activity row has a `user_id` column. The migrations `UserScope` (Knowledge) and `ActivityScope` (Security) fill it with the owner's ID for existing rows. Tag names are unique for each user, not for the installation. Planning rows already had the column.
- `KnowledgeDbContext` and `SecurityDbContext` carry a `UserScope` and a global query filter on it. A request's context is scoped to the signed-in user. A context nobody scoped has the empty scope and sees nothing, so a missed scope fails closed. Writes take the user ID from the same scope, never from a request field.
- OAuth grants store the user. A member cannot approve Mail permissions, and the access-token check refuses a disabled user.
- Rate limits count each signed-in browser user separately. The 600-a-minute web quota is per user. Public OAuth routes keep one shared quota.

## Manage people

**Settings → People** (owner only) lists everyone with when they joined and were last seen. **Disable** ends the member's browser sessions and closes their assistant connections at once, and refuses their next sign-in. **Enable** reverses it. **Remove** disables, runs one eraser per module and then deletes the user. The erasers delete the member's questions, tags and history, their activity, and their OAuth connections and tokens ([KnowledgeEraser](../../dotnet/DayByDay.Knowledge.Business.Question/Persistence/KnowledgeEraser.cs), [UserEraser](../../dotnet/DayByDay.Security.Business.Session/Users/UserEraser.cs)). A module that stores user data adds an `IUserDataEraser`, so features never reference each other. The owner cannot be disabled or removed.

REST: `GET /api/users`, `POST /api/users/{id}/disabled?value=true|false` and `DELETE /api/users/{id}`. All three answer `403 owner_only` to a member.

## Backups

A backup covers the signed-in user's records, which for the owner means the owner's. Planning rows are selected by user as well, so an owner's backup never carries a member's tasks and a restore never deletes them. An archive whose planning rows name another user is refused with `invalid_backup`. The archive format is unchanged (version 4) and carries no user ID. Restore replaces only the owner's Knowledge and activity rows, so members' data survives a restore. Backing up members' data is part of phase 2.

## Not done yet

- **Phase 2 status:** only the backup scoping above is done. The rest is not built, because each piece needs a live Google or OpenAI account to verify and rewrites file-based state that has one owner today: Mail and OpenAI keep their settings, mailbox state and keys in private files; Google grants live in one owner file set; the sync worker and the backup archive list are installation-wide. Members therefore have no Google sync, Mail, OpenAI or backups of their own.
- **Phase 2 plan:** Mail settings and notifications per user, OpenAI settings per user, per-user Google credentials stored encrypted, a per-user sync worker, and backups per user. Until then these stay with the owner.
- **Phase 3:** a privacy statement, abuse limits for open sign-up and a decision on whether to keep sign-up open by default.
- **Not checked live:** sign-in with a second real Google account.
