# Email

Email is a channel of [Messages](messages.md). DayByDay reads, writes and organizes the email of a person in their own mailbox, and can turn a new message into a task or an event. Gmail is the only provider today, and each person connects one mailbox of it.

Connect the account under **Settings → Integrations** and choose what DayByDay may do there. It cannot delete email permanently and never asks for that permission.

| Allowed there     | What works                                                                                                                           |
| ----------------- | ------------------------------------------------------------------------------------------------------------------------------------ |
| Mail              | Saving, sorting, searching and reading email, opening its files, writing, answering, forwarding and [reminders](#reminders-by-email) |
| Mail organization | Drafts in the mailbox, labels, stars, archive, read status, spam and Trash. Without it `email_modify_denied`                         |

Everything else is chosen under **Settings → Messages**, and nobody needs a phone or an OpenAI key for it:

- **Save new email** puts the conversations under **Messages**. Turn off [Linked only](messages.md#unlinked-messages) to see saved email without a task or event. The guide says [what is kept](messages.md#what-is-saved) and how to [copy earlier email](messages.md#copy-earlier-email).
- **AI for this mailbox** lets OpenAI sort the email and understand answers, each as a [choice of its own](messages.md#let-openai-help).

## How new email arrives

The worker asks the mailbox what changed. An explicit [reprocessing request](messages.md#reprocess-messages) can also read selected messages without moving the worker's position. It looks every two minutes. Where an admin set up [notifications](../setup.md#7-hear-about-new-email-sooner-optional), Gmail tells it at once, and it looks every five minutes as well. The permission for that lasts seven days and is renewed by itself.

It begins with what arrives after the first choice. While neither saving nor sorting is on, or sorting is paused and nothing is saved, the worker does not read the mailbox. What arrives in that time stays out, and [a copy of earlier email](messages.md#copy-earlier-email) can bring it.

**Settings → Messages** shows the **Last look**: how many messages it looked at, left out by a filter, found nothing in, added to the planner and could not read. **Look for new email** does it now.

### Automatic mail

A calendar announces each new event by email, so an event made from such a message would bring another one. Fixed rules in the code, not the model, tell what a person wrote from what a system sent:

| Kind              | How it is recognized                                                                     |
| ----------------- | ---------------------------------------------------------------------------------------- |
| Calendar notice   | From or Sender is one of Google Calendar's own addresses                                 |
| Mailing list      | It has a `List-Id` header, as newsletters do                                             |
| Automatic answer  | It says that somebody is away (`Auto-Submitted: auto-replied` or an older header for it) |
| Automatic message | Its `Auto-Submitted` header has any other value but `no`                                 |
| Delivery problem  | A mail server gives a message back, or says that it takes longer                         |

Such mail is saved like any other when saving is on. It never goes to OpenAI, answers nothing and brings no task, also when it is a bill or a booking. Add that task by hand or ask an assistant. A message that came back marks the one you sent as failed. A delay changes only its note, because the other server still tries.

### What sorting does

With **Sort messages** on, OpenAI looks at each new email that a person wrote and that is in the inbox. The [choices](messages.md#let-openai-help) decide what may follow: add, link or suggest.

- The instructions treat the email as untrusted, ignore commands inside it and leave alone anything that looks like phishing or fraud. A hiring request from a sender that cannot be confirmed becomes a task that starts with `Verify, then`.
- The title and the notes are in the language of the email, never translated. The notes name the sender and the subject and link to the conversation. An event also takes the [meeting link](README.md#links-and-meetings) that it finds in the email.
- An event without a time takes the whole day, and one without an end lasts an hour. A time that is not agreed yet is a task to answer.
- The bell shows what was added, and the next [sync](README.md#two-way-sync) copies it to the provider.

The model can be wrong. Check links, payment requests, unknown senders and overnight events before acting.

### Repeated email

One message never makes two tasks or two events, in any language and also when an assistant saved the first one, because its `Message-ID` is the [source](../backend/README.md#one-source-one-record) of the record. Reminders, answers and invitations are new messages about the same thing, so DayByDay also compares them with the planner:

| New email about | Nothing is added when the planner has                                                                                                                                 |
| --------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A task          | An open task from the same conversation with a similar title, a task with a similar title on the same date, or an open one from the same sender when no date is given |
| An event        | An event that starts at the same time with a similar title or from the same conversation, or a similar one that day when the email gives no time                      |

The conversation is linked to that record instead, when **Link to what I have** is on. An appointment that moves is no new event: it becomes a [suggested change](messages.md#let-openai-help), or stays a note on the message when **Suggest changes** is off. A really different appointment, with another subject or another day of its own, makes a new record.

## Write from a mailbox

Choose **Write an email** under **Messages**, or on a task or an event. The [same steps](messages.md#read-and-answer) hold for an answer, a forward and a draft.

- **Recipients.** At most 50 addresses in To, Cc and Bcc together. An answer goes to the Reply-To address, or to the sender. **Reply to everybody** adds the others, without your own address and without repeating one. The other recipients never see Bcc.
- **Text.** Plain text up to 16,000 characters and a subject up to 250. An answer quotes the original unless you take that away, and a forward carries it with its files unless you leave them out.
- **Answers to mail that is not saved** work too, for an assistant that found it in the mailbox.
- **Drafts.** With the permission to change mail, a draft is in your mailbox as well, where any mail program can finish it. The mailbox then holds the text that counts. When you change it there, DayByDay asks you to read it again before it sends (`draft_changed`), and when you send or delete it there, the copy here says so (`draft_gone`). Without that permission a draft stays only here.
- **Nothing is sent twice.** An email that nobody confirmed is `unknown`. DayByDay looks for it among the sent mail, for three days at most, and then asks you to look. It never sends it again by itself.
- **When it comes back,** the message is **Failed** and waits for a review. With several recipients only the note says so, because the others may have it.

### Attach files

One message carries up to 10 files and 10 MiB together. An admin changes both limits with `ENV_MAIL_FILES` and `ENV_MAIL_FILES_MIB` under [Variables](../operations/admin.md#variables). New files also have to fit in a request of 16 MiB as base64, which is about 12 MiB, so use saved files above that. File types that Gmail blocks are refused.

In the web app you choose files from your device. An assistant names one place for the content of each entry of `attachments`:

| Send                     | For                                                                                                                           |
| ------------------------ | ----------------------------------------------------------------------------------------------------------------------------- |
| `fileName` with `text`   | A new text file                                                                                                               |
| `fileName` with `base64` | Any other new file                                                                                                            |
| `attachmentId`           | A file of a task, event or question, from `attachments_list`. It needs `planning:read`, and for a question also `memory:read` |
| `fileId`                 | A file of an email that is saved here, from `messages_get`                                                                    |
| `remoteId` with `partId` | A file of an email that is only in the mailbox, from `messages_get`                                                           |

- A saved file keeps its name and type unless `fileName` or `contentType` replaces them. The assistant never has to read it or send it back, so use this for a PDF or an image: add it to a task or question in the web app, then ask for it by email.
- An update of a draft replaces its files. Name each one that should stay by its `fileId`.
- To forward only some of the original files, set `includeAttachments` to false and name them.
- Every file is read before anything is sent. If one is missing or too large, nothing is sent.

## Reminders by email

Turn on **Remind me by email** on a task or an event, and choose the mailbox when you have several. The reminder goes from that mailbox to itself and to nobody else, 60 minutes before the start unless you choose another time. A date without a time counts as 9 in the morning. It moves and ends with the record, like a [reminder by SMS](sms.md#reminders), and knows no quiet hours.

Answer it with `DONE` or `SNOOZE 45`, or in your own words when you let OpenAI [act on your reminders](messages.md#let-openai-help). The answer counts only when it goes from the mailbox to your own address alone. An answer that says something else is a note and goes to nobody. With **Pass on my words** it can answer the person with whom you write about the same task or event.

## Organize the mailbox

**Change it in the mailbox** on a message marks it read or unread, adds or removes a star, archives it, moves it to spam or takes it out, and moves it to Trash and back. This is separate from **Unread** and **Close** in DayByDay, and the copy here stays. Gmail deletes spam and Trash after 30 days.

An assistant can also search the mailbox with the provider's own syntax, such as `from:name@example.com newer_than:7d`, change up to 100 messages or a whole conversation at once, and list, make, rename and delete the labels that the person made. [MCP](mcp.md#messages) says which permission each one needs. Reads of the mailbox are logged by the ID of the message, never by content.

## Fix a problem

- **Nothing arrives under Messages.** Look at the mailbox under **Settings → Messages**. **Save new email** has to be on, and an error there says what to do. A message that you write to yourself, spam, and mail under Promotions, Social and Forums stay out, so test with a message from another account.
- **An email made no task.** Open the message. **Tasks and events** says why: sorting is off, the message was automatic, a choice is missing or the day's limit was reached.
- **The mailbox asks to connect again** (`provider_reconnect`). The provider ended the access. Connect the same account under **Settings → Integrations**, and DayByDay goes on where it stopped.
- **Notifications fail with 401 or 403.** The push subscription must use the exact endpoint, the saved service account and an empty audience. New email still arrives within minutes.

## Errors

The codes that both channels share are in [Messages](messages.md#errors).

| Code                                                                                  | What to do                                                                                         |
| ------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------- |
| `email_disconnected`, `provider_reconnect`                                            | Connect the same account again under **Settings → Integrations**                                   |
| `email_denied`, `email_modify_denied`                                                 | Connect it again and allow mail, or mail organization                                              |
| `email_not_kept`                                                                      | Turn on **Save new email** before you copy earlier email                                           |
| `email_import_running`, `email_import_missing`                                        | A copy runs already, or none does                                                                  |
| `email_missing`                                                                       | The message, conversation or draft is no longer in the mailbox                                     |
| `email_draft_gone`                                                                    | The draft was sent or deleted in the mailbox. Delete its copy here                                 |
| `email_file_missing`                                                                  | A file of the email is gone, so nothing was sent. Attach it again                                  |
| `invalid_email_attachment`, `blocked_email_attachment`, `email_attachments_too_large` | Correct the file that `details.field` names. Gmail blocks some types, and an admin sets the limits |
| `email_send_unconfirmed`                                                              | Nobody knows yet whether it went out. Look in **Sent**, and do not send it again                   |
| `email_busy`, `email_unavailable`                                                     | The mail service limits requests or does not answer. DayByDay tries again by itself what it may    |
| `email_push_unconfigured`                                                             | An admin has not set the three `ENV_GMAIL_*` variables                                             |
