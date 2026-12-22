# Admin

**Admin** is the owner's area for running the installation. It is at `#/admin` (for example `https://daybyday.example.com/#/admin`) and has four pages: **Overview**, **Variables**, **People** and **Storage**. Only the owner sees it and only the owner's session may call it: every `/api/admin/*` route answers `403 owner_only` to a member, and the sidebar hides the page from them. A member who opens `#/admin` is sent to Today. Everything that is common to users (their Google account, Mail, OpenAI key, assistant access, backups and preferences) stays in **Settings** and works as before.

## Overview

A summary of the installation: members and disabled members, assistant connections, whether sign-up, OAuth, the static MCP key and Google sync are on, how many variables are saved, whether the file store answers, and the **host settings**: the browser address, the assistant address, and the private assistant port. Host settings are read-only here because changing one needs a restart or a new tunnel (see [what stays a host setting](#what-stays-a-host-setting)). Each summary line opens the page that changes it.

## Variables

A variable is a named setting with a value: a de-para from a name to a value that is stored in the database (`security.variables`, one row each) and that replaces the Compose environment variable of the same name. The page groups them, shows where each value comes from and lets the owner **Save** a new value or **Reset** it. A change applies at once, without a restart, and is recorded in [Activity](../frontend/README.md#activity) as `variable_set` or `variable_reset` with the name and the old and new value.

| Variable                | Kind    | Default | Group            | Effect                                                                                                                     |
| ----------------------- | ------- | ------- | ---------------- | -------------------------------------------------------------------------------------------------------------------------- |
| `DAY_SIGNUP`            | flag    | on      | Sign-up          | Any Google account with a verified email may create a member account. Off closes sign-up to everyone but existing members. |
| `DAY_MAX_MEMBERS`       | count   | 25      | Sign-up          | Most members (disabled members count). `0` removes the limit. Refusal: `signup_full`.                                      |
| `DAY_SIGNUPS_PER_HOUR`  | count   | 10      | Sign-up          | Most accounts created in one hour that still exist. `0` removes the limit. Refusal: `signup_limited`.                      |
| `DAY_MEMBER_QUESTIONS`  | count   | 10,000  | Member limits    | Questions for each member. Refusal: `question_limit`.                                                                      |
| `DAY_MEMBER_TASKS`      | count   | 20,000  | Member limits    | Tasks for each member. Refusal: `task_limit`.                                                                              |
| `DAY_MEMBER_EVENTS`     | count   | 20,000  | Member limits    | Events for each member. Refusal: `event_limit`.                                                                            |
| `DAY_MEMBER_BACKUPS`    | count   | 10      | Member limits    | Stored archives for each member (the owner may keep 100). Refusal: `backup_limit`.                                         |
| `DAY_OAUTH`             | flag    | on      | Assistant access | Assistants may sign in with [OAuth](../integrations/oauth.md). Off closes the OAuth routes and ends new sign-ins.          |
| `DAY_MCP_STATIC_KEY`    | flag    | on      | Assistant access | The [static MCP key](../integrations/mcp.md) works. Off accepts OAuth tokens only.                                         |
| `DAY_SYNC`              | flag    | on      | Google sync      | Two-way [Google sync](../integrations/google-calendar.md#two-way-sync) runs for every user who connected Google.           |
| `DAY_SYNC_WEBHOOK`      | address | empty   | Google sync      | Public `https` address of `/api/planning/sync/notify`. Empty means Google is polled.                                       |
| `DAY_SYNC_POLL_MINUTES` | count   | 15      | Google sync      | Minutes between reads of Google when nothing arrives (1 to 1,440).                                                         |
| `DAY_SYNC_PARALLEL`     | count   | 4       | Google sync      | Users that sync at the same time (1 to 32). They share the owner's one Google client and quota.                            |

- **A flag** is `1` or `0`. **A count** is a whole number inside the range the page shows. **An address** is empty or an `https` URL whose path is exactly the one named, with no user name, query or fragment.
- **Where a value comes from.** The page shows one of three sources. **Saved** (the database) wins. If nothing is saved, the **environment** variable of the same name seeds the value. The shipped Compose file no longer passes these variables, so the seed matters only where the application runs with them set anyway: the native test host and a Compose override of your own. If neither is set, the **default** applies. A saved value that is no longer valid (an edited row, say) is ignored and the next source answers, so a bad row can never stop the application. For the two sync counts an out-of-range environment value is clamped into range. For the other counts an out-of-range environment value is ignored.
- **Reset** deletes the saved row, so the value falls back to the environment or the default.
- **Limits never apply to the owner.** `0` removes a limit, and a typo in an environment value keeps the default.
- **Freshness.** The server reads the table at most every 5 seconds and drops that copy after every save, so a change applies to the next request. If the database cannot be read, the application keeps using the last values it read, or the environment, rather than failing.
- **Errors.** A value that is not valid for the variable answers `variable_invalid` (422). An unknown name answers `variable_missing` (404).
- **Where in the code.** The catalogue is [Variables](../../dotnet/DayByDay.Security.Common.Domain/Variables.cs). [DatabaseVariables](../../dotnet/DayByDay.Security.Business.Session/Admin/DatabaseVariables.cs) resolves a value. The options classes (`UserOptions`, `MemberLimits`, `OAuthOptions`, `SyncOptions`) read it on each use instead of caching it at start-up. Add a new variable by adding one definition to the catalogue; the page, the API and the OpenAPI export pick it up.

REST (all owner-only): `GET /api/admin/overview`, `GET /api/admin/variables`, `PUT /api/admin/variables/{name}` with `{"value": "…"}` and `DELETE /api/admin/variables/{name}`.

## People

The page that was **Settings → People**: the list of members with when they joined and were last seen, the member places used and the hourly sign-up count, and **Disable**, **Enable** and **Remove**. The rules are in [People and member accounts](../security/multi-user.md#manage-people). The old address `#/settings/users` still opens it for the owner.

## Storage

**Storage** reports the object store that holds attachments and backups ([Object storage](../backend/object-storage.md)): which service and bucket answer (the address and region, never a key), and for each area (**Attachments**, **Backups**) how many files and bytes it holds, how many are still outside the store and how many nothing uses.

- **Move into the store** moves what is still outside it. For attachments that means rows written before the store existed, whose bytes are in the database: each file is copied, read back, compared by SHA-256 and only then does its row point at the stored copy and lose its database bytes. It stops at the first failure and says `storage_unavailable` or `attachment_unavailable`, so a second press continues. Backups have nothing to move (the one-time import does it).
- **Remove unused files** deletes stored files that nothing names: an attachment object without a row, and a backup whose index file was never written. They are what a write that failed half way leaves behind.
- The page disables both actions when the store does not answer. Both are recorded as `storage_move` and `storage_sweep`.

REST: `GET /api/admin/storage`, `POST /api/admin/storage/{area}/move` and `POST /api/admin/storage/{area}/sweep` (an unknown area answers `storage_area_missing`, 404).

## What stays a host setting

These are not variables. They decide who can reach the installation or where secrets sit, so they come from the host (Compose and `./daybyday`) and a restart:

| Setting                                                          | Why it is not in Admin                                                                 | Where                                                                    |
| ---------------------------------------------------------------- | -------------------------------------------------------------------------------------- | ------------------------------------------------------------------------ |
| `DAY_WEB_HOSTNAME`, `DAY_MCP_HOSTNAME`                           | They define the public origins, the tunnel and the OAuth issuer.                       | [Cloudflare Tunnel](../integrations/cloudflare-tunnel.md)                |
| `DAY_MCP_PORT`                                                   | The loopback port that Docker publishes for the connector.                             | [Cloudflare Tunnel](../integrations/cloudflare-tunnel.md)                |
| `DAY_OWNER_EMAIL`, `DAY_GOOGLE_*`, `DAY_VAULT_KEY`               | Who may be the owner, the Google client and the key that seals every stored grant.     | [Google](../integrations/google-calendar.md#give-the-client-to-the-host) |
| `DAY_OPENAI_API_KEY`, `DAY_OPENAI_MODEL`, `DAY_OPENAI_REASONING` | The one OpenAI Platform key and model for the whole installation.                      | [OpenAI](../integrations/openai.md)                                      |
| `DAY_TLS_CERT`, `DAY_TLS_KEY`, `PG*`                             | The local HTTPS certificate as PEM text and the database connection with its password. | [Operations](README.md#give-the-host-its-settings)                       |
| `DAY_STORAGE_*`                                                  | The endpoint and keys decide who can read every file.                                  | [Object storage](../backend/object-storage.md#configure-it)              |

The application reads no folder and no file for any of them. In Docker, `./daybyday` reads the values from private files on the host computer (`DAY_HOME/day.env` and `DAY_HOME/app`) when it starts Compose. Secrets are never variables in Admin and are never shown in it.

## Survey: what is administered where

| Concern                                             | Where it is                                                                                                                                                                          |
| --------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Sign-up, member limits, assistant access, sync      | **Admin → Variables** (built)                                                                                                                                                        |
| Members: list, disable, enable, remove              | **Admin → People** (built)                                                                                                                                                           |
| Attachments and backups: where they are, move, tidy | **Admin → Storage** (built)                                                                                                                                                          |
| Installation state and host settings                | **Admin → Overview** (built)                                                                                                                                                         |
| Google consent and Pub/Sub topic                    | **Settings → Google** and **Mail**. The Google client itself is a host setting. The owner-only parts could move to Admin. Not moved: members use the same tabs for their own grants. |
| Static MCP key rotation, OAuth connections          | **Settings → MCP access**. Owner-only controls could move to Admin.                                                                                                                  |
| Activity, history and the change log                | [Activity](../frontend/README.md#activity)                                                                                                                                           |
| Google, MCP, Gmail state and OpenAI settings        | Rows in PostgreSQL and environment variables. The backend keeps no file. See [Operations](README.md#give-the-host-its-settings).                                                     |

## Upgrade note for an existing installation

Compose no longer passes the thirteen variables in the table above, so a value an earlier release took from the shell or from `DAY_HOME` through Compose no longer reaches the application. Open **Admin → Variables** and save any value that differs from its default (for example `DAY_SIGNUP=0` or a changed limit). Until then the default applies. `DAY_BACKUP_DIR` is gone: backups are in the [object store](../backend/object-storage.md). For an installation that kept private folders, see [upgrading from a release that kept private folders](README.md#maintenance-incidents-and-removal).

## Verify

`AdminTests` covers saving, resetting, validation, the precedence, the freshness window and the storage actions against a disposable database. `AccountRemovalHostTests` checks the owner-only gate and CSRF through the real pipeline. The web `admin.spec.ts` covers the four pages, the member redirect and the saved-value flow. The `test-compose.py` drill reads the overview, storage and variables through the real images. **Not checked:** a variable changed on a live installation under real traffic, and Admin on WebKit or a phone.
