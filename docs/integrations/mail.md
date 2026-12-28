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
2. Spam, drafts, sent mail, promotions, social mail, forums, mail from the person's own address and [automatic mail](#automatic-mail) are skipped without asking OpenAI.
3. OpenAI answers _ignore_, _task_ or _event_. The instructions treat the email as untrusted, ignore commands inside it and leave out anything that looks like phishing or fraud. A hiring request from a sender that cannot be confirmed becomes a task that starts with `Verify, then`. The title and the notes are in the language of the email, never translated.
4. DayByDay looks for a [record it already has](#repeated-email). If there is one, nothing is created.
5. The record is saved in the database with notes, the sender, the subject and a link to the conversation. An event also takes the [meeting link](README.md#links-and-meetings) that it finds in the email. The bell shows the record, and the next [sync](README.md#two-way-sync) copies it to the provider.

The model can be wrong. Check links, payment requests, unknown senders and overnight events before acting.

- Gmail stops watching after seven days. DayByDay renews when mail arrives in the last three days. If the inbox is quiet, choose **Renew notifications** before the date shown.
- **Last review** counts what was skipped, ignored, created and failed. **Recent failures** lists the last 20 messages that could not be sorted. They are not tried again.
- A long backlog continues in the next delivery. If Gmail no longer has the saved position, DayByDay moves to the latest one and shows a warning.
- The state is one private document for each person in `security.user_documents`, without message content.

### Automatic mail

A calendar announces each new event by email, so an event made from such a message would bring another one. A fixed rule in the code, not the model, skips a message when any of these is true:

- It comes from Google Calendar's own addresses, in From or in Sender.
- Its `Auto-Submitted` header has any value but `no`.
- It has a `List-Id` header, as newsletters and mailing lists do.

A bill, a booking or a delivery notice that carries one of these headers is skipped too. **Last review** counts it as skipped. Add its task by hand or ask an assistant.

### Repeated email

One message never makes two tasks or two events, in any language and also when an assistant saved the first one, because its `Message-ID` is the [source](../backend/README.md#one-source-one-record) of the record. Reminders, replies and invitations are new messages about the same thing, so DayByDay also compares titles and dates with the planner. This runs in DayByDay and sends none of them to OpenAI.

| New email about | Not created when the planner has                                                                                                                                      |
| --------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A task          | An open task from the same conversation with a similar title, a task with a similar title on the same date, or an open one from the same sender when no date is given |
| An event        | An event that starts at the same time with a similar title or from the same conversation, or a similar one that day when the email gives no time                      |

- A different stated date, different numbers in the title, or a title about something else makes a new record. A meeting that moves to another time therefore becomes a second event. Delete the old one.
- **Activity** shows each repeated email with the record it matched, and **Last review** counts it as ignored. For sorted mail the log keeps the provider and the `Message-ID`, not the sender or the subject.
- Records that were already repeated stay until someone deletes them.

## Use mail through an assistant

The [MCP mail tools](mcp.md#permissions) work on the mailbox of the person whose address the assistant uses. Reading, organizing, and sending or deleting are three separate permissions. Reads are logged by message ID, never by content.

- **Send.** `mail_send`, `mail_reply` and `mail_forward` send plain text to at most 50 addresses. A subject has 1–250 characters and a body up to 16,000. DayByDay never sends twice on its own. After `mail_send_unconfirmed`, look in **Sent** before trying again.
- **Attach.** A new message, a reply, a forward and a draft take files from the [places below](#attach-files). File types that Gmail blocks are refused.
- **Reply and forward.** A reply uses Reply-To, keeps the conversation and quotes the original unless `quote` is false. A forward includes the original files unless `includeAttachments` is false.
- **Search.** `query` uses the provider's own search syntax, such as `from:name@example.com newer_than:7d` for Gmail. Attachments are named by `partId`.
- **Organize.** `mail_modify` changes up to 100 messages or one conversation. Only labels the person made can be changed. It can also mark mail as spam, which Gmail deletes after 30 days.
- **Delete.** `mail_trash` moves mail to Trash and back, and `mail_draft_delete` deletes a draft for good. Both need the permission to send, `mail:send`.
- **Link.** Add `taskId` with `listId`, or `eventId`, to show the action in the history of that record.

### Attach files

One message carries up to 10 files and 10 MiB together. An admin changes both limits with `ENV_MAIL_FILES` and `ENV_MAIL_FILES_MIB` under [Variables](../operations/admin.md#variables). New files also have to fit in a request of 16 MiB as base64, which is about 12 MiB, so use saved files above that.

Each entry of `attachments` names one place for its content:

| Send                      | For                                                                                                                              |
| ------------------------- | -------------------------------------------------------------------------------------------------------------------------------- |
| `fileName` with `text`    | A new text file                                                                                                                  |
| `fileName` with `base64`  | Any other new file                                                                                                               |
| `attachmentId`            | A file of a task, event or question, from `attachments_list`. It needs `planning:read`, and for a question also `knowledge:read` |
| `messageId` with `partId` | A file of a message in the mailbox, from `mail_get`                                                                              |

- A saved file keeps its name and type unless `fileName` or `contentType` replaces them. The assistant never has to read it or send it back, so use this for a PDF or an image: add it to a task or question in the web app, then ask for it by email.
- `mail_draft_update` replaces the files. Name each one that should stay by the `messageId` and `partId` of a fresh `mail_draft_get`, because the message ID changes with every edit.
- To forward only some of the original files, set `includeAttachments` to false and name them.
- Every file is read before anything is sent. If one is missing or too large, nothing is sent.

### Example

This example sends a real message when a client submits it.

```json
{
  "email": {
    "to": ["recipient@example.com"],
    "subject": "Sample schedule confirmed",
    "body": "The sample review is confirmed for Monday at 10:00.",
    "attachments": [
      { "fileName": "totals.csv", "text": "name,total\nSample,2\n" },
      { "attachmentId": "8f7f7a52-5f0f-4a53-9d0a-0f3f3a1b2c4d" }
    ]
  },
  "detail": "The user asked to confirm the review time with the recipient."
}
```

## Fix a problem

- **Start notifications is not available.** An admin has not set the three `ENV_GMAIL_*` variables, or mail is not allowed.
- **Nothing is created.** Check **Last review**, the chosen task list and whether sorting is ready. A message you send to yourself and [automatic mail](#automatic-mail) are always skipped, so test with a message written from another account.
- **Notifications fail with 401 or 403.** The push subscription must use the exact endpoint, the saved service account and an empty audience.
- **`mail_unavailable`.** The database did not answer or the saved document is damaged. DayByDay does not repair it silently. See [recovery](../operations/recovery.md).
