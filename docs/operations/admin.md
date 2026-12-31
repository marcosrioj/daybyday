# Admin

Admin appears for people with the `admin` role. It manages the installation, never other people's content. The questions and answers of others are also [encrypted](../security/encryption.md) in the database. The [first admin](../setup.md#4-make-the-first-admin) is made in the database, and any admin can give the role to others. Everyone else gets `admin_only` (403) from these routes.

Open **Admin** to start on **Overview**. All six tabs are visible on a phone too. Each has its own [address](../frontend/README.md#routes), so you can bookmark the page you use most.

| Tab           | What you can do                                                                                                                               |
| ------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| **Overview**  | Open People, Variables or Storage from the totals. Check sign-up, assistant connections, sync and storage. Copy the read-only host addresses. |
| **People**    | Search the listed accounts by email and filter by role or sign-in status. Change a role, disable or enable sign-in, or remove an account.     |
| **Variables** | Find a [setting](#variables) by name or description. Filter by group or by where the current value comes from.                                |
| **Storage**   | Check the connection, compare file usage and [remove unused files](#storage) in one area.                                                     |
| **OpenAI**    | Check whether email and texts are ready. Choose their [models, reasoning levels and daily limits](../integrations/openai.md).                 |
| **SMS**       | Check delivery and stop or resume sending. Jump to **Readiness**, **Numbers**, **Costs** or **Settings** on the [SMS page](sms.md).           |

## People

**Overview** counts all accounts. **People** lists up to the first 500 in order of creation. Search, filters and pagination work within that list. **Edit in Variables** opens the settings for sign-up and limits.

**Disable** ends the person's sessions, assistant access, sync and messages. **Enable** lets them sign in again. **Remove** asks for confirmation and deletes the account and its data permanently. The last active admin cannot be disabled, demoted or removed (`last_admin`). Admin changes appear in the activity of the admin who made them.

## Storage

Each bar shows the area's share of the stored bytes. **Pending email** includes the files of drafts and messages waiting to be sent. The [object store](../backend/object-storage.md) counts them together as one file per email. A dash means usage is unknown.

Choose **Remove unused files** beside an area, review the area and count, then confirm or cancel. Cleanup removes unreferenced files in that area across all accounts. It is unavailable while the store is offline or the area has no unused files.

## Variables

Search for a label, description or name such as `ENV_MAX_USERS`. **Save** applies one setting to the installation within a few seconds, without a restart. **Saved here** takes precedence over **From the host environment**, which takes precedence over **Built-in default**. **Reset** removes the saved value. The OpenAI and SMS tabs edit the same settings.

Filtering keeps your edits. If a refresh finds a different value, choose **Use current value** to discard your edit or **Keep my edit** to review it before saving. Switching tabs asks before discarding unsaved variable edits.

| Variable                                                                 | Default       | Effect                                                                                                                                                                           |
| ------------------------------------------------------------------------ | ------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ENV_SIGNUP`                                                             | on            | Anyone who signs in with a verified email gets an account. Off closes sign-up only.                                                                                              |
| `ENV_MAX_USERS`                                                          | 0             | The most accounts. `0` means no limit.                                                                                                                                           |
| `ENV_SIGNUPS_PER_HOUR`                                                   | 0             | The most new accounts in an hour. `0` means no limit.                                                                                                                            |
| `ENV_USER_QUESTIONS`                                                     | 10,000        | Questions each person may keep. `0` removes the limit, here and in the next two.                                                                                                 |
| `ENV_USER_TASKS`                                                         | 20,000        | Tasks each person may keep.                                                                                                                                                      |
| `ENV_USER_EVENTS`                                                        | 20,000        | Events each person may keep.                                                                                                                                                     |
| `ENV_USER_BACKUPS`                                                       | 10            | Backups each person may keep, at most 100. `0` means 100.                                                                                                                        |
| `ENV_MAIL_FILES`                                                         | 10            | The most files in one [email or draft](../integrations/email.md#attach-files) (1–50).                                                                                            |
| `ENV_MAIL_FILES_MIB`                                                     | 10            | The most MiB those files hold together (1–17). Gmail refuses larger messages.                                                                                                    |
| `ENV_OAUTH`                                                              | on            | Assistants may connect. Off stops every token.                                                                                                                                   |
| `ENV_SYNC`                                                               | on            | Two-way sync for everyone.                                                                                                                                                       |
| `ENV_SYNC_WEBHOOK`                                                       | empty         | The public address for [calendar notifications](../setup.md#6-hear-about-calendar-changes-sooner-optional).                                                                      |
| `ENV_SYNC_POLL_MINUTES`                                                  | 15            | Minutes between reads of a connected account.                                                                                                                                    |
| `ENV_SYNC_PARALLEL`                                                      | 4             | How many people sync at once (1–32). They share the client and quota of each provider.                                                                                           |
| `ENV_GMAIL_TOPIC`, `ENV_GMAIL_SUBSCRIPTION`, `ENV_GMAIL_SERVICE_ACCOUNT` | empty         | The Pub/Sub names with which Gmail [tells about new email at once](../setup.md#7-hear-about-new-email-sooner-optional). Without them DayByDay looks every two minutes.           |
| `ENV_OPENAI_MODEL`                                                       | empty         | The model that understands and sorts [messages](../integrations/openai.md) for everyone. It cannot be saved empty. This and the next seven are also under **Admin → OpenAI**.    |
| `ENV_OPENAI_REASONING`                                                   | model default | How much the model reasons about each message: none, minimal, low, medium, high, xhigh or max.                                                                                   |
| `ENV_OPENAI_SMS_MODEL`                                                   | as for email  | Another model for [text messages](../integrations/sms.md#what-openai-does-with-a-text).                                                                                          |
| `ENV_OPENAI_SMS_REASONING`                                               | as for email  | How much that model reasons: the same levels, or `default` to let the model decide.                                                                                              |
| `ENV_OPENAI_REPLIES_DAILY`                                               | 200           | Replies that OpenAI reads for one person in a UTC day, [over all accounts together](../integrations/openai.md#limits) (0–10,000). `0` stops the use, here and in the next three. |
| `ENV_OPENAI_SORTING_DAILY`                                               | 1,000         | Messages that it sorts for one person in a day (0–10,000).                                                                                                                       |
| `ENV_OPENAI_SMS_SORTING_DAILY`                                           | 200           | How many of them may be text messages (0–10,000).                                                                                                                                |
| `ENV_OPENAI_SENDER_DAILY`                                                | 20            | Messages of one sender that it sorts for a person in a day (0–1,000).                                                                                                            |

### Text messages

They are under **Admin → SMS** and in the same list. [Run text messages](sms.md) says when to change them. Prices are in millionths of `ENV_SMS_CURRENCY`: 8,300 is 0.0083 for one segment. The defaults are what Twilio's page for Canada showed in December 2026. They are no tariff, so copy yours from your account.

| Variable                                | Default    | Effect                                                                                                                                                                                                                      |
| --------------------------------------- | ---------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ENV_SMS_MODE`                          | disabled   | `disabled`, `simulation` (never contacts a provider) or `live`. A change cancels what waits.                                                                                                                                |
| `ENV_SMS_STOP`                          | off        | Stops every message at once. Arriving texts are still read, so that people can opt out.                                                                                                                                     |
| `ENV_SMS_LIVE_REMINDERS`                | off        | In live mode, reminders to a person's own phone.                                                                                                                                                                            |
| `ENV_SMS_LIVE_ACTIONS`                  | off        | In live mode, completing a task and repeating a reminder by reply.                                                                                                                                                          |
| `ENV_SMS_LIVE_PARTICIPANTS`             | off        | In live mode, messages to other people who agreed in writing, and notices about all answers.                                                                                                                                |
| `ENV_SMS_LIVE_REPLIES`                  | off        | In live mode, going on with a conversation, answering whoever wrote first, and sending the person what the owner answers from their phone. Off keeps that answer as a draft.                                                |
| `ENV_SMS_LIVE_RESPONSIBILITY`           | off        | In live mode, with the switch above, also messages to people who did not agree, on the [responsibility of the user](sms.md#turn-it-on-in-stages). The provider can block the number or the account.                         |
| `ENV_SMS_VERIFY_SERVICE`                | empty      | The Verify service (`VA…`) that proves a phone.                                                                                                                                                                             |
| `ENV_SMS_COUNTRIES`                     | CA         | Countries that may receive messages. Only `CA` is supported. Empty allows none.                                                                                                                                             |
| `ENV_SMS_USE_CASES`                     | all four   | What the registration covers: `reminders`, `notifications`, `appointments`, `replies`. Others are never sent.                                                                                                               |
| `ENV_SMS_BUDGET`                        | 1,000      | The most a month may cost, in cents (at least 1). Opt-outs work even when it is spent.                                                                                                                                      |
| `ENV_SMS_CURRENCY`                      | USD        | The currency of the provider's bill.                                                                                                                                                                                        |
| `ENV_SMS_PRICE_OUT`, `ENV_SMS_PRICE_IN` | 8,300 each | The provider's price for a sent and a received segment.                                                                                                                                                                     |
| `ENV_SMS_PRICE_CARRIER`                 | 8,700      | The highest carrier fee for a sent segment.                                                                                                                                                                                 |
| `ENV_SMS_PRICE_NUMBER`                  | 1,150,000  | The rent of a number for a month.                                                                                                                                                                                           |
| `ENV_SMS_PRICE_VERIFY`                  | 58,300     | One verification with its message.                                                                                                                                                                                          |
| `ENV_SMS_USER_DAILY`                    | 30         | Messages sent for one person in a UTC day (1–1,000).                                                                                                                                                                        |
| `ENV_SMS_RECIPIENT_DAILY`               | 10         | Messages one phone receives in a UTC day (1–100).                                                                                                                                                                           |
| `ENV_SMS_VERIFY_DAILY`                  | 20         | Verifications of the whole installation in a UTC day (1–1,000).                                                                                                                                                             |
| `ENV_SMS_VALID_MINUTES`                 | 240        | How long the provider may try to deliver a message (5–600).                                                                                                                                                                 |
| `ENV_SMS_KEEP_DAYS`                     | 180        | Days a conversation is kept after its last change, by text and by email, and an earlier phone and a removed person too (30–1,095). Also the maximum for [unlinked messages](../integrations/messages.md#unlinked-messages). |
| `ENV_SMS_QUARANTINE_DAYS`               | 90         | Days a number rests before somebody else can have it (30–3,650).                                                                                                                                                            |

### Limits

The limits are the same for everyone, admins included. A person at a limit can still read, edit and delete. Hostnames, keys and other [host settings](../setup.md#settings-reference) are not variables, because they decide who can reach the installation and need a restart.
