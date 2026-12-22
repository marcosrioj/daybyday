# Mail

Mail stays at the provider. DayByDay reads, sends and organizes it for the person who connected the mailbox, and can turn new messages into tasks and events. Connect the account and allow mail under **Settings → Integrations** ([permissions](README.md#connect-an-account)). Gmail is the only mailbox today.

| Allowed           | What works                                                                                        |
| ----------------- | ------------------------------------------------------------------------------------------------- |
| Mail              | Search, read, attachments, send, reply, forward and sorting                                       |
| Mail organization | Drafts, labels, stars, archive, read status and Trash. Fails with `mail_modify_denied` without it |

DayByDay cannot delete mail permanently and never asks for that permission.

## Sort new email

An admin prepares the [notifications](../setup.md#7-receive-new-email-optional) and the [OpenAI key](openai.md) once. Each person then opens **Settings → Mail**, ticks **Create tasks and events from relevant email**, chooses a task list and time zone, saves and chooses **Start notifications**.

1. Gmail tells DayByDay that a mailbox changed. DayByDay checks the signature, finds the person by the mailbox address and reads each new inbox message once.
2. Spam, drafts, sent mail, promotions, social mail, forums and mail from the person's own address are skipped without asking OpenAI.
3. OpenAI answers _ignore_, _task_ or _event_. The instructions treat the email as untrusted, ignore commands inside it and leave out anything that looks like phishing or fraud. A hiring request from a sender that cannot be confirmed becomes a task that starts with `Verify, then`.
4. DayByDay looks for a [record it already has](#repeated-email). If there is one, nothing is created.
5. The record is saved in the database with notes, the sender, the subject and a link to the conversation. The bell shows it, and the next [sync](README.md#two-way-sync) copies it to the provider.

The model can be wrong. Check links, payment requests, unknown senders and overnight events before acting.

- Gmail stops watching after seven days. DayByDay renews when mail arrives in the last three days. If the inbox is quiet, choose **Renew notifications** before the date shown.
- **Last review** counts what was skipped, ignored, created and failed. **Recent failures** lists the last 20 messages that could not be sorted. They are not tried again.
- A long backlog continues in the next delivery. If Gmail no longer has the saved position, DayByDay moves to the latest one and shows a warning.
- The state is one private document for each person in `security.user_documents`, without message content.

### Repeated email

Reminders, replies and invitations often describe one thing in several messages. The comparison uses the titles and dates in the planner. It runs in DayByDay and sends none of them to OpenAI.

| New email about | Not created when the planner has                                                                                                                                      |
| --------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A task          | An open task from the same conversation with a similar title, a task with a similar title on the same date, or an open one from the same sender when no date is given |
| An event        | An event that starts at the same time with a similar title or from the same conversation, or a similar one that day when the email gives no time                      |

- A different stated date, different numbers in the title, or a title about something else makes a new record. A meeting that moves to another time therefore becomes a second event. Delete the old one.
- **Activity** shows each repeated email with the record it matched, and **Last review** counts it as ignored.
- Records that were already repeated stay until someone deletes them.

## Use mail through an assistant

The [MCP mail tools](mcp.md#permissions) work on the mailbox of the person whose address the assistant uses. Reads are logged by message ID, never by content.

- **Send.** `mail_send`, `mail_reply` and `mail_forward` send plain text to at most 50 addresses. A subject has 1–250 characters and a body up to 16,000. DayByDay never sends twice on its own. After `mail_send_unconfirmed`, look in **Sent** before trying again.
- **Attach.** Up to 10 files and 10 MiB together, each as `text` or `base64` with a `fileName`. File types that Gmail blocks are refused.
- **Reply and forward.** A reply uses Reply-To, keeps the conversation and quotes the original unless `quote` is false. A forward includes the original files unless `includeAttachments` is false.
- **Search.** `query` uses the provider's own search syntax, such as `from:name@example.com newer_than:7d` for Gmail. Attachments are named by `partId`.
- **Organize.** `mail_modify` changes up to 100 messages or one conversation. `mail_trash` moves mail to Trash and back. Only labels the person made can be changed.
- **Link.** Add `taskId` with `listId`, or `eventId`, to show the action in the history of that record.

This example sends a real message when a client submits it.

```json
{
  "email": {
    "to": ["recipient@example.com"],
    "subject": "Sample schedule confirmed",
    "body": "The sample review is confirmed for Monday at 10:00.",
    "attachments": [{ "fileName": "totals.csv", "text": "name,total\nSample,2\n" }]
  },
  "detail": "The user asked to confirm the review time with the recipient."
}
```

## Fix a problem

- **Start notifications is not available.** An admin has not set the three `ENV_GMAIL_*` variables, or mail is not allowed.
- **Nothing is created.** Check **Last review**, the chosen task list and whether sorting is ready. A message you send to yourself is always skipped, so test from another account.
- **Notifications fail with 401 or 403.** The push subscription must use the exact endpoint, the saved service account and an empty audience.
- **`mail_unavailable`.** The database did not answer or the saved document is damaged. DayByDay does not repair it silently. See [recovery](../operations/recovery.md).
