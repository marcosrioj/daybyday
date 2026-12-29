# Admin

Admin appears for people with the `admin` role. It manages the installation, never other people's content. The questions and answers of others are also [encrypted](../security/encryption.md) in the database. The [first admin](../setup.md#4-make-the-first-admin) is made in the database, and any admin can give the role to others. Everyone else gets `admin_only` (403) from these routes.

| Page          | What it does                                                                                                                                |
| ------------- | ------------------------------------------------------------------------------------------------------------------------------------------- |
| **Overview**  | Accounts, assistant connections, switches, the store and the read-only host settings                                                        |
| **Variables** | Settings that change while DayByDay runs                                                                                                    |
| **People**    | Give or take the admin role, block or unblock sign-in, and remove an account with everything it holds                                       |
| **Storage**   | Where files live and how much they use, and **Remove unused files**                                                                         |
| **OpenAI**    | Whether the [key](../integrations/openai.md) is set, and the models and reasoning levels for email and for text messages                    |
| **SMS**       | Readiness, numbers and who has each, problems, costs, the [settings](#text-messages) and the switch that stops every [text message](sms.md) |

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
| `ENV_OPENAI_SMS_MODEL`                                                   | as for email  | The model that reads [text messages](../integrations/sms.md#your-own-words-with-openai). Also under **Admin → OpenAI**.                                  |
| `ENV_OPENAI_SMS_REASONING`                                               | as for email  | How much that model reasons: the same levels, or `default` to let the model decide. Also under **Admin → OpenAI**.                                       |

### Text messages

They are under **Admin → SMS** and in the same list. [Run text messages](sms.md) says when to change them. Prices are in millionths of `ENV_SMS_CURRENCY`: 8,300 is 0.0083 for one segment. The defaults are what Twilio's page for Canada showed in December 2026. They are no tariff, so copy yours from your account.

| Variable                                | Default    | Effect                                                                                                                                                                                              |
| --------------------------------------- | ---------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ENV_SMS_MODE`                          | disabled   | `disabled`, `simulation` (never contacts a provider) or `live`. A change cancels what waits.                                                                                                        |
| `ENV_SMS_STOP`                          | off        | Stops every message at once. Arriving texts are still read, so that people can opt out.                                                                                                             |
| `ENV_SMS_LIVE_REMINDERS`                | off        | In live mode, reminders to a person's own phone.                                                                                                                                                    |
| `ENV_SMS_LIVE_ACTIONS`                  | off        | In live mode, completing a task and repeating a reminder by reply.                                                                                                                                  |
| `ENV_SMS_LIVE_PARTICIPANTS`             | off        | In live mode, messages to other people who agreed in writing, and notices about all answers.                                                                                                        |
| `ENV_SMS_LIVE_REPLIES`                  | off        | In live mode, going on with a conversation, answering whoever wrote first, and sending the person what the owner answers from their phone. Off keeps that answer as a draft.                        |
| `ENV_SMS_LIVE_RESPONSIBILITY`           | off        | In live mode, with the switch above, also messages to people who did not agree, on the [responsibility of the user](sms.md#turn-it-on-in-stages). The provider can block the number or the account. |
| `ENV_SMS_VERIFY_SERVICE`                | empty      | The Verify service (`VA…`) that proves a phone.                                                                                                                                                     |
| `ENV_SMS_COUNTRIES`                     | CA         | Countries that may receive messages. Only `CA` is supported. Empty allows none.                                                                                                                     |
| `ENV_SMS_USE_CASES`                     | all four   | What the registration covers: `reminders`, `notifications`, `appointments`, `replies`. Others are never sent.                                                                                       |
| `ENV_SMS_BUDGET`                        | 1,000      | The most a month may cost, in cents (at least 1). Opt-outs work even when it is spent.                                                                                                              |
| `ENV_SMS_CURRENCY`                      | USD        | The currency of the provider's bill.                                                                                                                                                                |
| `ENV_SMS_PRICE_OUT`, `ENV_SMS_PRICE_IN` | 8,300 each | The provider's price for a sent and a received segment.                                                                                                                                             |
| `ENV_SMS_PRICE_CARRIER`                 | 8,700      | The highest carrier fee for a sent segment.                                                                                                                                                         |
| `ENV_SMS_PRICE_NUMBER`                  | 1,150,000  | The rent of a number for a month.                                                                                                                                                                   |
| `ENV_SMS_PRICE_VERIFY`                  | 58,300     | One verification with its message.                                                                                                                                                                  |
| `ENV_SMS_USER_DAILY`                    | 30         | Messages sent for one person in a UTC day (1–1,000).                                                                                                                                                |
| `ENV_SMS_RECIPIENT_DAILY`               | 10         | Messages one phone receives in a UTC day (1–100).                                                                                                                                                   |
| `ENV_SMS_VERIFY_DAILY`                  | 20         | Verifications of the whole installation in a UTC day (1–1,000).                                                                                                                                     |
| `ENV_SMS_VALID_MINUTES`                 | 240        | How long the provider may try to deliver a message (5–600).                                                                                                                                         |
| `ENV_SMS_KEEP_DAYS`                     | 180        | Days a closed conversation, an earlier phone and a removed person are kept (30–1,095).                                                                                                              |
| `ENV_SMS_QUARANTINE_DAYS`               | 90         | Days a number rests before somebody else can have it (30–3,650).                                                                                                                                    |

### Limits

The limits are the same for everyone, admins included. A person at a limit can still read, edit and delete. Hostnames, keys and other [host settings](../setup.md#settings-reference) are not variables, because they decide who can reach the installation and need a restart.
