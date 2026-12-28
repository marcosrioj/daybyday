# Admin

Admin appears for people with the `admin` role. It manages the installation, never other people's content. The questions and answers of others are also [encrypted](../security/encryption.md) in the database. The [first admin](../setup.md#4-make-the-first-admin) is made in the database, and any admin can give the role to others. Everyone else gets `admin_only` (403) from these routes.

| Page          | What it does                                                                                          |
| ------------- | ----------------------------------------------------------------------------------------------------- |
| **Overview**  | Accounts, assistant connections, switches, the store and the read-only host settings                  |
| **Variables** | Settings that change while DayByDay runs                                                              |
| **People**    | Give or take the admin role, block or unblock sign-in, and remove an account with everything it holds |
| **Storage**   | Where files live and how much they use, and **Remove unused files**                                   |
| **OpenAI**    | Whether the [key](../integrations/openai.md) is set, and the model and reasoning level                |

Blocking or removing someone ends their sessions, assistants, sync and mail at once. The last active admin cannot be blocked, demoted or removed (`last_admin`). Admin changes are recorded in the admin's own activity.

## Variables

A saved value wins over an environment variable of the same name, which wins over the default. A change applies within a few seconds, without a restart. **Reset** goes back.

| Variable                                                                 | Default       | Effect                                                                                                                                                   |
| ------------------------------------------------------------------------ | ------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ENV_SIGNUP`                                                             | on            | Anyone who signs in with a verified email gets an account. Off closes sign-up only.                                                                      |
| `ENV_MAX_USERS`                                                          | 0             | The most accounts. `0` means no limit.                                                                                                                   |
| `ENV_SIGNUPS_PER_HOUR`                                                   | 0             | The most new accounts in an hour. `0` means no limit.                                                                                                    |
| `ENV_USER_QUESTIONS`                                                     | 10,000        | Questions each person may keep. `0` removes the limit, here and in the next two.                                                                         |
| `ENV_USER_TASKS`                                                         | 20,000        | Tasks each person may keep.                                                                                                                              |
| `ENV_USER_EVENTS`                                                        | 20,000        | Events each person may keep.                                                                                                                             |
| `ENV_USER_BACKUPS`                                                       | 10            | Backups each person may keep, at most 100. `0` means 100.                                                                                                |
| `ENV_MAIL_FILES`                                                         | 10            | The most files in one [email or draft](../integrations/mail.md#attach-files) (1–50).                                                                     |
| `ENV_MAIL_FILES_MIB`                                                     | 10            | The most MiB those files hold together (1–17). Gmail refuses larger messages.                                                                            |
| `ENV_OAUTH`                                                              | on            | Assistants may connect. Off stops every token.                                                                                                           |
| `ENV_SYNC`                                                               | on            | Two-way sync for everyone.                                                                                                                               |
| `ENV_SYNC_WEBHOOK`                                                       | empty         | The public address for [calendar notifications](../setup.md#6-hear-about-calendar-changes-sooner-optional).                                              |
| `ENV_SYNC_POLL_MINUTES`                                                  | 15            | Minutes between reads of a connected account.                                                                                                            |
| `ENV_SYNC_PARALLEL`                                                      | 4             | How many people sync at once (1–32). They share the client and quota of each provider.                                                                   |
| `ENV_GMAIL_TOPIC`, `ENV_GMAIL_SUBSCRIPTION`, `ENV_GMAIL_SERVICE_ACCOUNT` | empty         | The Pub/Sub names for [new email](../setup.md#7-receive-new-email-optional).                                                                             |
| `ENV_OPENAI_MODEL`                                                       | empty         | The model that sorts [email](../integrations/openai.md) for everyone. It cannot be saved empty. Also under **Admin → OpenAI**.                           |
| `ENV_OPENAI_REASONING`                                                   | model default | How much the model reasons about each [email](../integrations/openai.md): none, minimal, low, medium, high, xhigh or max. Also under **Admin → OpenAI**. |

The limits are the same for everyone, admins included. A person at a limit can still read, edit and delete. Hostnames, keys and other [host settings](../setup.md#settings-reference) are not variables, because they decide who can reach the installation and need a restart.
