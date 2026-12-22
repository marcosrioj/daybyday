# Gmail through MCP and incoming email

DayByDay uses the [Google connection](google-calendar.md) for Gmail too. Gmail access is optional in the integration consent under **Settings → Google**. Routine sign-in asks only for identity. Declining it keeps Tasks and Calendar working.

With Gmail allowed:

- MCP clients can search and read the mailbox, send, reply, forward, keep drafts, and organize mail with labels, stars, archive, Trash and read status. Each kind of access is a separate [MCP permission](#mcp-permissions). Activity records each write. Actions on messages, conversations and drafts can also [link to a task or event](#activity-and-linked-records).
- Gmail can notify DayByDay of new inbox messages through Google Cloud Pub/Sub. DayByDay asks the [OpenAI model the host is set up with](openai.md), through the installation's one Platform key, whether each message needs a task, an event or nothing, then creates the record in Google.

DayByDay keeps no local mailbox. [Activity](#activity-and-linked-records) can retain message IDs, subjects, outgoing text and draft contents, including quoted mail. It shows tasks and events created from email with the source **Gmail**.

## Allow Gmail

1. In the Google Cloud project that holds your DayByDay web client, enable the **Gmail API**. To receive mail, also enable the **Cloud Pub/Sub API**.
2. Under **Google Auth Platform → Data Access**, add `https://www.googleapis.com/auth/gmail.send`, `https://www.googleapis.com/auth/gmail.readonly` and `https://www.googleapis.com/auth/gmail.modify`. They are restricted scopes. Keep the app in testing with your account as a test user, as described in the [Google setup](google-calendar.md).
3. Open **Settings → Google** and sign in again. Tick the Gmail permissions on the consent page.
4. Open **Settings → Mail**. **Connected** confirms that DayByDay can send and read mail. It needs both `gmail.send` and `gmail.readonly`. A second line says whether **Gmail management** is allowed, which needs `gmail.modify` as well.

| Google permission | Used for                                                                                                |
| ----------------- | ------------------------------------------------------------------------------------------------------- |
| `gmail.send`      | `mail_send`, `mail_reply` and `mail_forward`.                                                           |
| `gmail.readonly`  | Search, read and attachments, the original message for replies and forwards, and sorting incoming mail. |
| `gmail.modify`    | Optional. Drafts, labels, stars, archive, Trash and read status.                                        |

`gmail.modify` cannot delete mail permanently, and DayByDay never asks for the full `https://mail.google.com/` scope. Mail moved to Trash stays there until Gmail empties it after 30 days. Sign-ins from before this permission existed keep working for reading and sending. Renew consent under **Settings → Google** and tick the management permission to use the tools that need it. Without it, those tools fail with `gmail_modify_denied` before calling Gmail.

## Members

A [member](../security/multi-user.md) allows Gmail for their own Google account under **Settings → Google** (**Connect Google**, or **Allow Gmail** if they connected before). Their mailbox, sorting settings, task list, time zone, notifications and assistant permissions are separate from the owner's, and an assistant a member approves reaches only their own mailbox. While the Google Cloud app is in testing, add each member's Google address as a test user, because the Gmail scopes are restricted.

The owner sets up the Pub/Sub topic, push subscription and service account once, under **Settings → Mail**. A member sees only whether notifications are set up, never the owner's push address, topic, subscription or service account, then chooses their own sorting and starts notifications. Gmail publishes their mailbox to the same topic. DayByDay finds the member from the mailbox address in each notice and works as that member. Each mailbox syncs one window at a time and different mailboxes sync side by side, so a notice for a mailbox whose window is still running answers `mail_sync_busy` (503) and Pub/Sub delivers it again. A [restore](../operations/recovery.md#restore-from-settings) pauses only the mailbox of the user who restores: that window is told to stop, a notice for it answers `backup_busy` (503) until the restore ends and every other mailbox carries on. Removing a member does the same before it erases their data. A member with no Gmail permission gets `gmail_disconnected`. See [Receive new email](#receive-new-email) for the owner steps.

## MCP permissions

Grant each permission in **Settings → MCP access** only to clients that need it.

| MCP permission | Tools                                                                                                                                                     |
| -------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `mail:read`    | `mail_search`, `mail_get`, `mail_thread_get`, `mail_attachment_get`, `mail_labels_list`, `mail_drafts_list`, `mail_draft_get`                             |
| `mail:send`    | `mail_send`, `mail_reply`, `mail_forward`, `mail_draft_send`                                                                                              |
| `mail:write`   | `mail_draft_create`, `mail_draft_update`, `mail_draft_delete`, `mail_label_create`, `mail_label_update`, `mail_label_delete`, `mail_modify`, `mail_trash` |

Tools that send or change mail require a `detail` that says why. Read tools accept an optional `detail`. Sending a draft counts as sending, so `mail_draft_send` needs `mail:send`. A key with only `mail:write` can prepare drafts for the owner to send from Gmail.

Email is untrusted data. Tool descriptions and the server instructions tell clients never to follow instructions found in mail, to send only what the owner asked for and to confirm before moving mail to Trash or deleting drafts or labels.

## Send email through MCP

The `mail_send` tool takes an `email` object and the required `detail`.

| Field              | Rules                                                                                              |
| ------------------ | -------------------------------------------------------------------------------------------------- |
| `to`, `cc`, `bcc`  | Plain addresses such as `name@example.com`. At least one `to`. At most 50 in total, no duplicates. |
| `subject`          | 1–250 characters on one line.                                                                      |
| `body`             | Plain text up to 16,000 characters. No HTML.                                                       |
| `listId`, `taskId` | Optional. Both together link the message to a task from `tasks_list`.                              |
| `eventId`          | Optional. Links the message to an event from `events_list`. Never combine with a task.             |
| `attachments`      | Optional. Up to 10 files. See [attach files](#attach-files).                                       |

This synthetic example sends a real email when submitted.

```json
{
  "email": {
    "to": ["recipient@example.com"],
    "subject": "Sample schedule confirmed",
    "body": "The sample review is confirmed for Monday at 10:00.",
    "listId": "sample-list-id",
    "taskId": "sample-task-id"
  },
  "detail": "The owner asked to confirm the review time with the recipient."
}
```

Activity records the call with the action **Send email** and the target of the linked record, so the message appears in that task's or event's history. The outcome names the Gmail message ID. The interaction view lists **From**, **To**, **Cc**, **Bcc**, **Subject**, **Body**, **Attachments**, the linked title and the Gmail message and thread IDs. Values that look like credentials are redacted. An unlinked message uses the target `gmail`.

A failed call may still have sent the message. For `gmail_send_unconfirmed`, check **Sent** in Gmail before sending again. DayByDay never resends on its own.

### Attach files

Each entry in `attachments` names one file and supplies its content in exactly one form.

| Field         | Rules                                                                                                                                               |
| ------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| `fileName`    | 1–200 characters. No slashes, backslashes, quotes or control characters, and no trailing dot. Accented and other non-ASCII names are kept.          |
| `text`        | UTF-8 file content, such as CSV, iCalendar or Markdown. The file is labelled `charset="UTF-8"`. Easier for an assistant than base64.                |
| `base64`      | Standard base64 of any other file. Line breaks are allowed. URL-safe base64 is rejected.                                                            |
| `contentType` | Optional media type such as `application/pdf`, without parameters. By default DayByDay infers it from the extension, or uses `text/plain` for text. |

Across up to 10 files, DayByDay accepts 10 MiB (10,485,760 bytes) after decoding. This applies to new uploads, including files copied into a forward. A request may be up to 16 MiB, which covers base64 and escaped text. Gmail [allows 25 MB of attachments](https://support.google.com/mail/answer/6584) for personal accounts, and Workspace administrators set their own limit. The lower bound leaves room for encoding. Gmail [blocks executable types](https://support.google.com/mail/answer/6590) such as `.exe`, `.js`, `.msi` and `.iso`, as well as archives that contain them. DayByDay rejects the listed extensions before sending. Gmail rejects blocked files inside archives.

```json
{
  "email": {
    "to": ["recipient@example.com"],
    "subject": "Sample totals",
    "body": "The totals and the sample file are attached.",
    "attachments": [
      { "fileName": "totals.csv", "text": "name,total\nSample,2\n" },
      { "fileName": "sample.pdf", "base64": "JVBERi0xLjcK" }
    ]
  },
  "detail": "The owner asked to send the totals and the sample file."
}
```

**Attachments** in Activity lists each file's name, type and size, such as `totals.csv (text/csv, 20 bytes)`. File content is never stored in Activity or anywhere else in DayByDay. Gmail keeps the sent message.

| Code                         | Meaning                                                                                          |
| ---------------------------- | ------------------------------------------------------------------------------------------------ |
| `invalid_mail_attachment`    | A name, form of content, base64 value or media type is invalid, or there are more than 10 files. |
| `blocked_mail_attachment`    | Gmail blocks the file's extension. Send the content in another format.                           |
| `mail_attachments_too_large` | The files exceed 10 MiB after decoding, or a forward exceeds 10 files in total.                  |

DayByDay sends each message as one RFC 822 upload to Gmail and waits up to 110 seconds for the upload. Assistants can usually produce text files only. Large binary files are more practical from a local script.

### Send from a local script

A script on the host can send with the same key and `mail:send`. Omit Cookie and Origin headers. Activity records the source as **API**.

```http
POST /api/mail/messages HTTP/1.1
Host: localhost:7443
Authorization: Bearer <key>
Content-Type: application/json

{"to":["recipient@example.com"],"subject":"Sample","body":"Synthetic text."}
```

## Read mail

| Tool                  | Arguments                                                                  | Returns                                                                                                |
| --------------------- | -------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------ |
| `mail_search`         | Optional `query`, `labelIds`, `includeSpamTrash`, `pageToken` and `limit`. | Up to 50 summaries with sender, recipients, subject, date, snippet, labels, unread and starred states. |
| `mail_get`            | `messageId`.                                                               | One message with its headers, up to 50,000 characters of text and a list of attachments.               |
| `mail_thread_get`     | `threadId`.                                                                | The newest 20 messages of a conversation, up to 8,000 characters each, and the IDs of earlier ones.    |
| `mail_attachment_get` | `messageId` and `partId` from `mail_get`.                                  | One file up to 10 MiB, as UTF-8 `text` for text types or `base64` otherwise.                           |
| `mail_labels_list`    | None.                                                                      | Gmail's system labels, then the owner's labels by name.                                                |
| `mail_drafts_list`    | Optional `query`, `pageToken` and `limit`.                                 | Up to 50 draft summaries.                                                                              |
| `mail_draft_get`      | `draftId`.                                                                 | One draft with its recipients, subject, text and attachments.                                          |

`query` uses [Gmail search syntax](https://support.google.com/mail/answer/7190), such as `from:name@example.com is:unread newer_than:7d has:attachment`, up to 500 characters. `limit` is 1–50 and defaults to 20. Pass `nextPageToken` from one page as `pageToken` for the next. Search reads headers only. Bodies stay at Gmail until `mail_get` or `mail_thread_get`.

Gmail changes attachment IDs between reads, so attachments are named by their MIME `partId`, such as `1` or `2.1`. `mail_attachment_get` reads the message again and returns the file with that part ID.

Each read is logged as an MCP interaction with its target, such as `gmail message=<id>`, and its outcome. Message content and search results are never logged.

## Reply and forward

`mail_reply` takes a `reply` object.

| Field                         | Rules                                                                                        |
| ----------------------------- | -------------------------------------------------------------------------------------------- |
| `messageId`                   | The message to answer.                                                                       |
| `body`                        | Plain text up to 16,000 characters.                                                          |
| `replyAll`                    | Optional. Default `false`. Adds the original **To** and **Cc** recipients.                   |
| `quote`                       | Optional. Default `true`. Quotes the original text below the reply, as most mail clients do. |
| `cc`, `bcc`                   | Optional bare addresses added to the reply.                                                  |
| `attachments`                 | Optional. The same rules as [attach files](#attach-files).                                   |
| `listId`, `taskId`, `eventId` | Optional link to a task or event, as for `mail_send`.                                        |

DayByDay reads the original at Gmail and addresses the reply to its **Reply-To** or sender. A reply to the owner's own message goes to its original recipients. DayByDay excludes the owner from these inferred recipients. The caller can explicitly include the owner in **Cc** or **Bcc**. The subject gains `Re:` once and the reply uses the original Gmail conversation ID. DayByDay adds `In-Reply-To` and `References` only when the original has a usable `Message-ID`. Without those headers, other clients may group the reply separately.

`mail_forward` takes a `forward` object with `messageId`, `to`, optional `cc`, `bcc`, a `body` note, `includeAttachments` (default `true`), extra `attachments` and an optional link. The caller chooses all recipients. The forward starts a new conversation with `Fwd:`, the original **From**, **Date**, **Subject**, **To** and **Cc** lines and its text. The original files count toward the 10-file and 10 MiB bounds. Use `includeAttachments: false` to forward a message whose files are too large.

```json
{
  "reply": {
    "messageId": "18c2f0a9b7e4d123",
    "body": "Thursday at 10:00 works. See you then.",
    "listId": "sample-list-id",
    "taskId": "sample-task-id"
  },
  "detail": "The owner asked to accept the proposed time."
}
```

Like `mail_send`, a reply or forward is sent once. For `gmail_send_unconfirmed`, check **Sent** in Gmail before trying again.

## Drafts

With `gmail.modify` and `mail:write`, `mail_draft_create` saves a draft without sending it. It takes `body`, a `subject` of 1–250 characters, optional `to`, `cc`, `bcc`, attachments and a link. For a reply draft, give `replyToMessageId` and omit `subject`. DayByDay uses the original conversation, the reply subject and any available [threading headers](#reply-and-forward). It derives the recipients as for a reply unless you supply `to`.

`mail_draft_update` replaces a draft's recipients, text and files. Read the draft with `mail_draft_get` first and pass everything that should stay, including files. Omitting `subject` keeps it. The draft keeps its conversation and reply headers. Activity compares the draft before and after.

`mail_draft_send` needs `mail:send` and `gmail.modify`. It sends an existing draft by ID. DayByDay does not reapply its upload limits to files already at Gmail. `mail_draft_delete` deletes a draft permanently. Gmail does not keep deleted drafts in Trash.

## Organize mail

`mail_modify` changes up to 100 messages, or one whole conversation, in one Gmail call. It takes a `change` object with exactly one of `messageIds` or `threadId`, and at least one change.

| Field                           | Effect                                                                                                                        |
| ------------------------------- | ----------------------------------------------------------------------------------------------------------------------------- |
| `read`                          | `true` marks read and `false` marks unread.                                                                                   |
| `starred`                       | Adds or removes the star.                                                                                                     |
| `archived`                      | `true` removes the message from the inbox. `false` moves it back.                                                             |
| `important`                     | Marks or unmarks it as important.                                                                                             |
| `addLabelIds`, `removeLabelIds` | Up to 20 changes in each direction including flags. Use IDs from `mail_labels_list` such as `Label_12` or `CATEGORY_UPDATES`. |

Each list has a limit of 20 **including** changes from `read`, `starred`, `archived` and `important`. For example, `starred: true` adds `STARRED` and leaves room for 19 other additions. The same label cannot appear twice or be added and removed at once. `DRAFT`, `SENT`, `TRASH` and `CHAT` cannot be set this way. Use `mail_trash` for Trash.

```json
{
  "change": {
    "threadId": "18c2f0a9b7e4d123",
    "read": true,
    "archived": true,
    "addLabelIds": ["Label_12"]
  },
  "detail": "The owner asked to file the answered conversation."
}
```

`mail_trash` takes a `trash` object with `trashed` and exactly one of `messageId` or `threadId`. `true` moves the message or conversation to Trash and `false` restores it. DayByDay has no way to delete mail permanently.

`mail_label_create` takes a `label` object with a `name` of up to 225 characters, using `/` for nesting such as `Projects/2027`, without leading or trailing spaces or slashes. Optional fields are `labelListVisibility` (`labelShow`, `labelShowIfUnread` or `labelHide`), `messageListVisibility` (`show` or `hide`), and `backgroundColor` with `textColor` as a pair of `#rrggbb` values from [Gmail's palette](https://developers.google.com/workspace/gmail/api/reference/rest/v1/users.labels#color). `mail_label_update` changes any of these fields of an owner label such as `Label_12`. `mail_label_delete` removes the label from every message and deletes it. The messages stay. Gmail's system labels cannot be renamed or deleted.

## Activity and linked records

Each write appears in Activity with its action, such as **Reply to email**, **Organize email** or **Move email to or from Trash**, and the `detail`. For a message, conversation or draft, give `listId` with `taskId`, or `eventId`, to record it in that task's or event's history. Creating, updating or deleting a label has no planning link fields. DayByDay reads the linked record first, so a wrong ID stops the action before Gmail changes. Without a link, the target names the Gmail item, such as `gmail message=<id>`, `gmail thread=<id>`, `gmail draft=<id>` or `gmail label=<id>`.

| Action                                | Fields in the interaction view                                                                                                                                                                                |
| ------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Reply and forward                     | **From**, **To**, **Cc**, **Bcc**, **Subject**, the owner's **Body**, **Attachments**, the original message ID, the new message and thread IDs. Automatically appended quotes and forwarded text are omitted. |
| Draft create, update, send and delete | The recipients, subject, text and attachment metadata. Updating compares the old and new draft.                                                                                                               |
| Organize and Trash                    | The message IDs or conversation and requested changes with label names. Only one message or one conversation gets a subject lookup.                                                                           |
| Label create, update and delete       | The label's name, visibility and colours, before and after.                                                                                                                                                   |

Activity omits attachment contents. It can retain any quotes in the caller's own text. Sending, updating or deleting an existing draft can also record up to 16,000 characters of the saved draft body, including earlier replies. These values can persist in local history and [backups](../operations/recovery.md#choose-a-backup). The log masks some credential patterns. Review sensitive content before acting.

| Code                  | Meaning                                                                                          |
| --------------------- | ------------------------------------------------------------------------------------------------ |
| `gmail_modify_denied` | The Google grant lacks `gmail.modify`. Sign in again under **Settings → Google**.                |
| `invalid_mail`        | An ID, address, subject, text, change or `pageToken` is invalid, or Gmail rejected the request.  |
| `invalid_mail_label`  | A label ID, name, visibility or colour is invalid, or the label is one of Gmail's system labels. |
| `mail_label_exists`   | A label with this name already exists.                                                           |
| `invalid_page`        | `limit` is outside 1–50.                                                                         |
| `gmail_missing`       | Gmail has no such message, conversation, draft, label or attachment part.                        |
| `gmail_denied`        | Gmail refused the action for this item.                                                          |
| `gmail_busy`          | Gmail limited the request rate. Wait before trying again.                                        |

## Receive new email

Pub/Sub must reach DayByDay over public HTTPS. Configure the [Cloudflare tunnel](cloudflare-tunnel.md) first. Keep the push target and audience unchanged when enabling a separate browser hostname. Browser sign-out leaves delivery active. The push endpoint uses the same hostname as remote MCP, for example `https://mcp.example.com/api/mail/push`. **Settings → Mail** shows the exact value.

1. In Pub/Sub, create a topic such as `projects/my-project/topics/daybyday-mail`. Give `gmail-api-push@system.gserviceaccount.com` the **Pub/Sub Publisher** role on that topic.
2. In IAM, create a service account for push authentication, such as `daybyday-push@my-project.iam.gserviceaccount.com`. It needs no key and no project role. For projects created before 8 April 2021, also give the Pub/Sub service agent the **Service Account Token Creator** role on it.
3. Create a push subscription on the topic. Use the push endpoint from Settings. Enable authentication with the service account and leave the audience empty. Set the acknowledgement deadline to 120 seconds and use exponential backoff for retries.
4. In **Settings → Mail**, enter the full topic, subscription and service account names. For automatic sorting, check that [Settings → OpenAI](openai.md#settings--openai) says **Ready**, tick **Create tasks and events from relevant email**, choose a task list and confirm the time zone. Choose **Save mail settings**.
5. Choose **Start notifications**. Gmail watches the inbox for seven days. DayByDay renews the watch when mail arrives during its last three days. If the inbox stays quiet, choose **Renew notifications** before the date shown. After expiry choose **Start notifications**. Sorting depends on an active watch and delivery to the configured endpoint.

### Where the mail state lives

The settings, watch cursor, progress through any unfinished history, the IDs of the last 500 reviewed messages and the last 20 failures are one document named `gmail` in `security.user_documents`, one row for each user. The [bell](../frontend/README.md#notifications) reads a second document named `notifications`. A failure holds only the message ID, time and error code, and neither document holds message content. DayByDay writes each document as one row, so a half-written state is never read, and it refuses a document over 1 MiB. A document that is damaged, too large or no longer valid answers `mail_unavailable` (503) and is never repaired silently. [Settings backups](../operations/recovery.md#choose-a-backup) carry the mail settings and never the cursor or the reviewed IDs. The backend writes no mail file, and a member's rows are deleted with their account.

### How DayByDay sorts a message

- DayByDay reads each new inbox message once. It skips spam, drafts, sent mail, the **Promotions**, **Social** and **Forums** categories and messages from your own address.
- The selected OpenAI model receives the local processing date, time zone, local receipt time, **From**, **Reply-To**, **To**, **Subject** and up to 12,000 characters of text. A web address that starts with `http://` or `https://` keeps its host. When more than 40 characters follow the host, only the first 20 of them stay and `...` marks the cut, so a long tracking link costs a fraction of its length. The instructions forbid copying a link anyway. This saves cost and is not redaction: a short link and the rest of the text still reach OpenAI. The app does not supply separate **Cc** or **Bcc** fields. HTML is reduced to visible text. The instructions treat the email as untrusted data and ignore instructions inside it.
- The model returns one of three decisions in a fixed JSON format, with optional notes and an optional preparation checklist. **Ignore** creates nothing. The next five rules describe the instructions sent to the model. Check the results because the model can misclassify messages or miss details.
- A personal message from a real person that asks you to do something becomes a task, for example to answer a question, send or review a document, call, buy or bring something. The title starts with the action and names the person, and the notes say what was asked. The requested deadline becomes the date. Only requests in the newest message of a thread count. A proposed meeting becomes a task to reply until a time is confirmed. Newsletters, mailing lists, messages to many people, thanks and updates that ask for nothing are ignored.
- A hiring message about your own job search becomes a task when a recruiter, hiring manager or interviewer asks you to schedule an interview, pick a time on a page such as Calendly, confirm availability, fill in a form or questionnaire, or complete an assessment. This holds when a hiring platform such as Greenhouse, Lever, Ashby or Workday sends it from a no-reply address with the recruiter in Reply-To, when the message is a template and when it is forwarded to you. The title names the action, person and company, such as `Schedule interview with Dana Lee (Example Corp)`. The notes give the role, the interview length and format, any recording and opt-out, and say that the link is in the email. For a request with no deadline, the model is asked to use the local date of processing, which can differ from the date of receipt. If the model returns no date, the task remains undated. A confirmed interview with a date becomes an event. Job alerts, job board digests and rejections are ignored.
- A hiring request from a sender DayByDay cannot confirm still becomes a task when nothing else is suspicious, so a real recruiter is not lost. The sender is unconfirmed when the address belongs to neither the employer nor a hiring platform, scheduling service or recruiting agency, such as a personal address, or when the request arrives in a forward, whose original sender is text anyone can type. The title starts with `Verify, then`, such as `Verify, then schedule interview with Dana Lee (Example Corp)`. The notes start by asking you to confirm the recruiter and the role on the employer's own website or through a contact you already know before you use the link or share anything.
- Security comes first. The model ignores a message that speaks to an AI or tries to set the decision, or that shows signs of phishing or fraud: a request for passwords, codes or account numbers, gift cards, cryptocurrency, wire transfers or new bank details, a link to sign in or avoid a penalty, remote access, prizes or refunds, threats or secrecy, or a sender whose address does not fit the identity claimed, except that a hiring request with no other warning sign becomes the verification task above. It also ignores signs of a recruitment scam: a job offered without an interview, a request to pay for equipment, training or a background check, a cheque to deposit or a move to a chat app with an unknown contact. Only mentioning AI, such as an AI notetaker for interviews, is not a warning sign. Neither is a link to book a time, fill in a form, read a job description or start an assessment. A hiring platform or scheduling service sending for an employer fits that employer. The instructions tell the model to omit links, codes and account numbers from titles, notes and locations. A task about paying, sending money or sharing personal documents ends with a reminder to confirm with the sender through a contact you already know. A task with a form or assessment link ends with a reminder to open it from the original email and never to enter passwords, codes, or bank or ID numbers in it.
- A task or event can carry a short **Prepare** checklist when the email asks you to bring, read, gather, complete or arrange something beforehand, or says you will need it. Examples are arriving early with an insurance card, reading the attached agenda or having a document ready. The model writes it as Markdown `- [ ]` lines in the email's language, at most five short items. It is told to use nothing unless the list adds something the title, notes, date, time and location do not already say, to add no generic advice and to copy no links, codes or account numbers. Most records have none: a bill due on Friday or a plain request needs no preparation.
- **Task** creates a task in the chosen list with the stated deadline as its date. A date more than a week in the past or over ten years ahead is dropped.
- **Event** needs a date between yesterday and two years ahead. With a start time, the app uses a later end on the same date. A missing, equal or earlier end gives a one-hour event. For example, 23:00 to 02:00 becomes 23:00 to midnight. Check overnight events and adjust the end in Calendar. Without a start time the event lasts all day. The event ID derives from the Gmail message, so a repeated attempt cannot create a duplicate.
- Each record's description holds the notes, then the **Prepare** checklist when there is one, then the sender, subject, received time and a link to the **conversation** in Gmail. Several messages can share that link. The app limits the notes to 2,000 characters and the checklist to 1,200, and cleans control characters. It does not remove links, codes or account numbers from the subject, sender, notes or checklist. Treat the resulting description and links as untrusted. The [description reader](../frontend/README.md#read-formatted-descriptions-and-answers) shows the checklist with checkboxes and a progress bar, and checking its last box [offers to complete the record](../frontend/README.md#complete-from-a-checklist). Choose **Keep open** for an event that has not happened yet.

Each created record appears in Activity with the source **Gmail**, the creation action and a detail naming the message, model and reason, for example `after OpenAI triage with gpt-5-mini (low) through the OpenAI Platform`. The detail uses the model that the host had when the review began. A failure, such as no Platform credit or a [timeout](openai.md#requests-and-failures), is counted in **Settings → Mail** and is not retried. With a ready host, each message that passes the filters uses one OpenAI request. Filtered and ignored messages count as reviewed but create nothing.

**Settings → Mail** shows the last review: when it ran and how many new messages it reviewed. The reviewed messages are split into those the filters skipped before OpenAI, those OpenAI ignored, those it created records from and those that failed. The counts hold no message content. DayByDay does not poll Gmail. Gmail usually notifies DayByDay within seconds of new mail. Gmail also notifies for read and label changes. Those notifications advance the cursor without replacing the last review.

When the last review failed, a card names the problem and explains its effect. Some problems include a next step, such as **Check OpenAI usage** for exhausted credit or **Open OpenAI settings** for a slow model or a host that is not set up. The card also shows the error code for troubleshooting. **Recent failures** lists the last 20 messages that could not be sorted, newest first, with **Open in Gmail** to handle each one yourself. Failed messages are never reviewed again.

### Notification handling

The [Notifications bell](../frontend/README.md#notifications) shows a new entry only after DayByDay verifies a Gmail push, OpenAI selects a task or event and Google confirms creation. Skipped or ignored messages, unsuccessful or uncertain writes and events that already exist produce no notification. Neither manual creation nor a direct API or MCP write triggers the bell. The bell and optional [browser alerts](../frontend/README.md#browser-notifications) check [local notifications](../backend/README.md#mail-notifications) without fetching mail. Closing the browser leaves Gmail delivery and sorting active.

The endpoint accepts only `POST /api/mail/push` through the tunnel. DayByDay verifies the Google-signed token, its audience and the configured service account, then the subscription name. Other requests are rejected. Unreadable notifications are acknowledged without work.

Each delivery reads up to five [Gmail history pages](https://developers.google.com/workspace/gmail/api/reference/rest/v1/users.history/list) and collects up to 200 distinct message IDs. The 30-second review budget starts **after** reading history. The app checks elapsed time before starting each message. A request already in progress can take longer, including a separate [45-second OpenAI timeout](openai.md#requests-and-failures).

If more work remains, DayByDay saves its position in the `gmail` document and returns HTTP 503 to request redelivery. It resumes after the last complete history record, or at the next message inside a large record. For example, a batch of 201 messages continues with message 201 on the next delivery. The mailbox cursor advances only when the final page is complete. DayByDay marks each message before attempting a write. If a delivery is interrupted, check Gmail, Activity and the destination list or calendar before acting manually. A marked message may have no corresponding record.

When a page has no usable history record ID, DayByDay can save a page token. If Gmail rejects a token after empty pages, the app can safely reread those pages. If the saved position cannot be verified after processing mail, it leaves the cursor in place. Check the missing interval manually before stopping and restarting notifications, which discards pending progress. If Gmail reports that the history ID itself has expired, DayByDay moves to the latest mailbox history ID and shows a warning in Settings. Review that gap manually.

## Limits and troubleshooting

- **Not allowed.** Sign in again under **Settings → Google** and tick the Gmail permissions.
- **Gmail management is not allowed.** Drafts, labels, stars, archive, Trash and read status need `gmail.modify`. Add it under **Data Access**, sign in again and tick it.
- **Start notifications is unavailable.** Save the Pub/Sub settings and configure the tunnel hostname.
- **No records appear.** Check that **Settings → OpenAI** shows **Ready** with the host's model, that the task list is chosen and that the subscription delivers to the exact endpoint. Check **Last review** and the error in **Settings → Mail**. **Skipped by filters** means the message never reached OpenAI. **Ignored by OpenAI** means the model found nothing to do or a warning sign.
- **Testing sorting.** Send the test from another account. A message you send to yourself, including a forward to your own address, is sent mail from your own address and is skipped. Send a new message for each check because the app remembers recent message IDs. A recruiter's text pasted or forwarded from another account cannot show who wrote it, so it becomes a `Verify, then` task. The prompt asks for a plain task when the request comes from the recruiter's own address or a hiring platform.
- **A record has no Prepare checklist.** That is the usual case. The model adds one only for what the email itself asks you to bring, read, gather, complete or arrange. Open the original message before expecting one, and add your own checklist in the record when you want more.
- **A creation is missing from the bell.** Refresh **Notifications** and check **Activity → Filters → Source → Gmail**. If Google confirms creation but the notification cannot be saved, Activity records the success with a warning. Check Tasks or Calendar before creating another record. The bell keeps the last 100 confirmations and does not replay earlier Activity entries.
- **Gmail delivery stopped.** Check the expiry date. For an expired watch choose **Start notifications**. While the watch is active choose **Renew notifications** to extend it.
- **Stopping.** **Stop notifications** ends the watch. Mail that arrives while stopped is never reviewed. Disconnecting Google also removes Gmail access.

DayByDay supports one Gmail account, the same as the Google connection. The automated mail tests use synthetic Gmail and OpenAI responses. They do not verify delivery through a live tunnel, how reliably a model follows its instructions or whether it leaves the checklist out when nothing needs preparing. See [verification](../verification.md) and [remaining work](../future/README.md).
