# Privacy statement

This page is the source of the **Privacy** section in Settings and of the statement shown before sign-in (`#/privacy`). The text in [privacy.tsx](../../apps/web/src/domains/settings/privacy.tsx) must say what this page says. It is a plain description of what one installation does, not a legal agreement, and nobody has reviewed it as one.

## Who is responsible

One person, the owner, runs the installation on their own computer and decides who may sign in. There is no company behind an installation, no advertising, no analytics and no tracking cookie. A member's questions go to the owner, who is the only contact. The statement has no contact field because the application cannot know how the owner wants to be reached.

## What is kept, where and for how long

| What                                                                      | Where                                                           | Who can read it in the application                    | Until                                                                                      |
| ------------------------------------------------------------------------- | --------------------------------------------------------------- | ----------------------------------------------------- | ------------------------------------------------------------------------------------------ |
| Google email, Google subject ID, joined and last-seen times               | `security.users`                                                | The owner, on **People**                              | The account is removed                                                                     |
| Questions, answers, tags and their history                                | `knowledge.*`                                                   | The member only                                       | Removed with the account. A member's question history older than 180 days is trimmed       |
| Tasks, events, lists, checklists and their history; attachment files      | `planning.*`; the attachment bytes in the object store          | The member only                                       | Removed with the account. Record history older than 180 days is trimmed                    |
| Activity log                                                              | `security.activity`                                             | The member only                                       | Removed with the account                                                                   |
| Assistant (OAuth) connections, approvals and audit events                 | `security.oauth_*`                                              | The member only                                       | Removed with the account. Tokens are stored as hashes                                      |
| Google refresh token                                                      | `security.google_grants`, AES-256-GCM, key in `user-grants.key` | Nobody in the application                             | Disconnected or removed. A restored dump without the key cannot open it                    |
| Gmail sorting settings, watch cursor, reviewed message IDs, notifications | Private folder `google/users/<id>` on the host                  | The member only                                       | Removed with the account                                                                   |
| OpenAI API key and model choice                                           | `security.openai_keys`, AES-256-GCM, key in `user-grants.key`   | Nobody in the application, the key is shown as a hint | Removed with the account or **Remove key**. A restored dump without the key cannot open it |
| Backups                                                                   | The object store, `backups/<user>/`, in `DAY_HOME/storage`      | The member only                                       | The member deletes them or the account is removed                                          |
| Sign-in cookie and anti-forgery cookie                                    | The browser                                                     | The member's browser                                  | Sign-out or expiry                                                                         |
| Theme, locale and page-size choices, seen reminders                       | The browser's local storage                                     | The member's browser                                  | The member clears it                                                                       |

Message bodies are **not** stored. The activity log keeps what an assistant changed, which can include message IDs, subjects and the text of mail it sent or edited, the same as for the owner.

## What leaves the installation

- **Google** receives the sign-in and, once a member connects Google, their Tasks, Calendar and Gmail requests under the permissions they approved. The member's Google account settings list and revoke that access.
- **OpenAI** receives, only when a member turned on email sorting and saved their own key, the sender, recipients, subject and up to 12,000 characters of each new inbox message so the model can decide whether it becomes a task or an event. It is sent with the member's key, so OpenAI's terms and billing apply to the member.
- **The connection provider** the owner chose (for example a Cloudflare tunnel) carries every request to the installation and can see that traffic exists.
- **Nothing else.** The application calls no analytics, error-reporting or advertising service. Its logs stay on the host. Database content, exports and local secrets are plaintext on the owner's disk, as [Security](README.md#what-remains-visible) lists.

## What the owner can and cannot see

In the application, the owner sees each member's email, when they joined and when they were last seen on **People**. They cannot open a member's questions, planning data, activity, mail state, OpenAI key or backups. Another member cannot either. [Multi-user](multi-user.md#how-data-stays-apart) describes how this is enforced and tested.

The owner also administers the computer, the database and the object store, so they **can** read files, database rows, attachments and backups on it. A member's Google token and OpenAI key are encrypted with a key kept on the same computer, which protects a copied database but not an administrator of that computer. The statement says this to every member before and after sign-in.

## Keeping, copying and deleting

- A member can create a backup in **Settings → Backups** and download it. It carries their records and settings but never a key or a Google grant. This is the export.
- **Settings → Privacy → Remove my account** deletes the account after the member types their own email. The owner can also remove a member on **People**. Both run the same removal: Knowledge, tasks, events and the rest of the planning data, activity, OAuth connections, the Google grant, Gmail files, the OpenAI key and every backup. See [Removal](multi-user.md#removal).
- Removal does not revoke access at Google or OpenAI, and does not delete copies the owner or the member made elsewhere, such as a database dump or a downloaded archive. The statement says so.
- The owner's own account is the installation. It cannot be removed from the application (`owner_cannot_be_changed`).

## Limits and what is not promised

- The owner decides who may join: turning `DAY_SIGNUP` off in Admin closes sign-up, `DAY_MAX_MEMBERS` and `DAY_SIGNUPS_PER_HOUR` bound it, and per-member caps bound what each person stores (see [limits](multi-user.md#limits-for-open-sign-up)).
- No security review has been done by anyone outside the project. The owner can stop the installation at any time and members should keep their own backup.
- A member's change history, for questions and for tasks and events, is deleted after 180 days by the first save of each hour. The questions, tasks and events themselves stay. The owner's own question history is not trimmed.
- Nobody records that a member read this statement. Adding that needs a column and migration and has not been decided.

## Checks

- The statement renders before sign-in and in Settings: Playwright `sign-in.spec.ts` (privacy opens before sign-in and leads back) and `users.spec.ts` (the owner reads it, a member removes their account only after typing their email).
- Removal is covered by `AMemberRemovesTheirOwnAccountAfterTypingTheirEmail` in `UserTests` and, through the real host pipeline with every table that names a user checked in the database, by `AccountRemovalHostTests` and `PlanningEraserTests`. Until the second of those was written, a removed member's tasks, events and history stayed in the database although this statement said they were deleted.
- The wording of this page against the screen text was compared by reading both on 21 December 2026. There is no automated check that they stay equal.
