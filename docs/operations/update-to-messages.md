# Update to Messages

For an installation where email is still under **Settings → Mail**. Later ones need nothing from this page. The update brings email and text messages together under [Messages](../integrations/messages.md) and moves what belongs to them.

| Before                                                     | Now                                                                                     |
| ---------------------------------------------------------- | --------------------------------------------------------------------------------------- |
| **Settings → Mail**, and **Settings → Integrations → SMS** | **Settings → Messages**. Accounts are still connected under **Settings → Integrations** |
| The assistant tools `mail_…` and `sms_…`                   | [`messages_…`](../integrations/mcp.md#messages)                                         |
| The permissions `mail:…` and `sms:…`                       | `messages:email:…` and `messages:sms:…`, each with the same reach                       |
| The schema `sms`, and two documents about email            | The schema `messages`                                                                   |

**It keeps** every text conversation with its people, consents, opt-outs, reminders, links, states and costs, the service numbers, what waits to be sent, every choice, the bell, and the connected accounts and assistants.

**It adds nothing by itself.** No email is saved, no earlier email is copied, and OpenAI gets nothing that it did not get before. Each person decides about that afterwards.

The addresses that Google and Twilio call stay the same, so nothing changes there or at Cloudflare.

## Before

1. Tell everybody. Whoever has no [encryption key](../security/encryption.md#create-or-change-your-key) yet sees a notice about it. Email of a person without a key is not sorted after the update until they create one.
2. [Export the database](recovery.md#export-the-database). Keep both files in one private place, and `app/vault-key` in another. This export is the only way back.
3. Note the revision that runs now (`git rev-parse HEAD`).

## Update

1. Check out the new revision and run `./setup.sh`. It builds the images, stops DayByDay, moves the data and starts again.
2. The tool prints `Moved to messages:` with four counts, and then `Database migrations complete.`
3. Run `./daybyday doctor`, and `./daybyday tunnel check --sms` where text messages are on.
4. Compare **Admin → SMS** with what you know: the numbers, who has them, the costs of the month and what waits.

What arrives meanwhile is not lost. Twilio tries again, and DayByDay compares its list every hour. A mailbox is read from where the reading stopped, as long as Gmail still knows it, which is about a week.

**If the update stops, nothing was changed.** Everything is one transaction, and it compares the rows of each person and the costs before and after. Check out the revision that you noted and run `./setup.sh` to go on with it as before.

| Message                                                          | Meaning                                                                                                        |
| ---------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------- |
| `Unsupported … migration history` or `Incomplete database`       | The database is not from a released revision, or a part of it is missing                                       |
| `… under its former name and under its present one`              | Something else made a schema with a name that DayByDay needs. Look at what is in it before you remove anything |
| `The document mail of user … cannot be read`                     | The email settings of that person are damaged. It names the user ID and shows no content                       |
| `Not every text message was moved`, `Not everything … was moved` | A count is different. Keep the export, and report it                                                           |

## What people find

- **Sorting email goes on** for whoever had it on with notifications: OpenAI adds tasks and events by itself, to the same list and in the same time zone. New uses, such as linking or understanding answers, are off.
- **Sorting without notifications** did nothing before. The choice is still there, and waits until the person allows it for that mailbox under **Settings → Messages → AI**.
- **Email does not show under Messages** before the person chooses **Save new email**. Then **Copy earlier email** can bring what was there before. An email that was sorted earlier is known by its ID only, so it is not sorted again.
- **Text messages that OpenAI read** keep that: understanding replies stands for five choices now, and adding tasks and events for four. Each can be turned off alone.
- **Assistants stay connected** with the permissions they had. Their tools have other names, so start a new conversation or load the tools again. One that asks for a permission by its former name is refused (`invalid_scope`) and has to be connected again. A call that was made just before the update is not repeated under the new name: look at the result first.
- **Backups in Settings** from before can still be restored.

## Go back

The earlier revision cannot read the new schema. It starts again from the export, in a new folder:

1. Run `./daybyday backup` once more, to look something up later. Write down who was blocked, and who took back a consent in DayByDay, since the first export.
2. Run `./daybyday down`. From here on this installation must not send again.
3. Check out the earlier revision, [restore the first export](recovery.md#restore-an-export) with it, and put `app/vault-key` in place before the first `up`.
4. Nothing goes out yet. What waited in the export is cancelled, because the newer revision may have sent it. [Let this installation send](sms.md#after-a-restore) reads what Twilio received since the export, so every `STOP` counts.
5. Before that, block the people again, and record again the consents that were taken back. Look at the message log at Twilio before anybody writes to the same people again.
6. Everybody connects their phone again, and an assistant that is refused too.

Everything that was saved since the first export is only in the second one. Email is still in the mailbox, and connected tasks and events come back with the next sync.
