# Daily use

Everything here is the same for every person. Records are saved in DayByDay and work without any connected account.

## Plan

- **Today** shows open work, overdue tasks first, the day's events and the questions of **Memory** that still need an answer. Type a title and press Enter to add a task for the day.
- **Calendar** shows tasks and events by week, day or list. A task counts on its scheduled date or its deadline, whichever comes first.
- A **task** can have a list, a parent, a description, a scheduled date, a deadline, a priority, an estimate, reminders, a repeat rule, a checklist and attachments.
- A **repeating task** is one record on its next open date. Completing it marks it done and creates the task for the following date.
- An **event** can last all day or have times, repeat, and carry guests, a meeting link, reminders and attachments. Editing one date of a series changes only that date. Guests are never invited by DayByDay.
- **Block time** on a task drafts an event with its title. The two records stay separate.
- The same request makes one record. A task with the title, dates and list of an open one, an event with the title and start of another, or a question with the words of a saved one is not added again, and DayByDay says so.
- Select up to 25 records to change them in one review. Tasks can be completed, reopened, rescheduled, given a priority, moved to another list or deleted. Events can be deleted, and questions can take or lose tags.
- After such a change, **Undo** stays at the bottom of the page until you use it or close it. After you complete, reopen or defer one task, it stays for ten seconds. **Undo last change** on a record does the same later, and says when several records changed together. An undo takes back the whole change, also the next date of a repeating task, or nothing when one of the records was edited since. History is kept for 180 days.
- **Search** finds words in tasks, in questions and their answers, and in the events of the next 62 days. It also opens pages and tags.

Descriptions and answers accept Markdown, including tables, code and `- [ ]` checklists. To edit one part in place, use the pencil beside it. In a table, choose **Edit table** first. A description of up to 50,000 characters is shown formatted. A longer text is shown as it is.

A box in such a text is saved as soon as you check it, and you can go on to the next one without waiting. **Check all** sets every box of the text. In a table, the box in a column heading sets that column, or only the rows that **Filter rows** shows.

## Keep answers

**Memory** is what you and your assistants remember. It is made of questions, answers and tags, and holds facts, decisions and preferences, such as "When should I schedule customer calls?" Each question has one answer, and an empty answer keeps the question open. Tags group questions. Renaming or deleting a tag changes every question that uses it. It is also the [central memory of your assistants](../integrations/mcp.md#central-memory). With your yes, an assistant is told to look there before it replies, ask you when no answer fits and save what you tell it. Your other assistants with permission then know it too.

Your questions and answers, with their history, are [encrypted](../security/encryption.md) with a key of your own. You and your assistants read and search them as before. If a notice says that they are not encrypted yet, create your key under **Settings → Encryption**.

A question has 1–500 characters, an answer up to 8,000 and at most 12 tags. A tag has 1–48 letters, digits, spaces, dots, underscores or hyphens.

## Connect other services

- **An account** under **Settings → Integrations** copies tasks and events both ways. [How sync works](../integrations/README.md#two-way-sync).
- **Your mailbox** comes with that account when you allow mail. You can write, answer and forward from DayByDay, save new email here, and get reminders by email. [Email](../integrations/email.md).
- **Your phone** can get reminders by SMS and answer them, and you can text somebody about a task or an event, when an admin offers it. Turn off **Linked only** in **Messages** to see texts without a task or event. Connect it under **Settings → Messages → SMS**. [Text messages](../integrations/sms.md).
- **An assistant** connects at your own address under **Settings → MCP access**. There you say for each one whether DayByDay is your central memory, and write rules for all of them. After a no, DayByDay asks again in 30 days, or when you choose. A yes is not asked again. [MCP](../integrations/mcp.md).

## Follow your messages

**Messages** holds the conversations of your mailbox and your phone, the last changed first. Each one names the tasks and events it is about, and you find it on their pages too. You can use one channel without the other. [Messages](../integrations/messages.md) explains all of it.

- **Linked only** starts on. Turn it off to see [unlinked messages](../integrations/messages.md#unlinked-messages), including suggestions. When AI sorts a message without a link, it stays silent and its saved copy expires after 7 days by default. Link the conversation before then to keep the message for the usual time.
- Open a conversation to read it, answer, link it to a task or an event, block the person or see how far a message came.
- Under each message stands what DayByDay did with it and why, also when that is nothing.
- [Reprocess messages](../integrations/messages.md#reprocess-messages) runs the arrival steps again with your current choices. It can spend OpenAI credit, change a task, event or reminder and queue a reply. For a task or event that changed, open **Activity → View changes** on the record to see [how the message was processed](../integrations/messages.md#message-processing-in-activity).
- When you allow it under **Settings → Messages → AI**, OpenAI understands answers in your own words, makes a task or an event of a message or links it to one, and suggests a change that you confirm with one tap. Each of these is a choice of its own, for everything or for one account.
- **Needs review** shows what waits for you: a suggestion, an answer that was not clear, or a message that did not arrive.

## Check what changed

- **Activity** lists what you, your assistants and your messages did. It says that a message was sent and never what it said. A change by an assistant shows its name after the source, such as **MCP - Claude**. Filter it by source, action or status, or search for an assistant's name. **Changes only** shows what was created, edited or deleted, and an edit with its old and new text. You can add a note to an entry. The page of each task, event and question has the **Activity** of that record: every change to it, by you or an assistant, in a batch or alone. It includes checklist, files, undo and moves to another list. A date of a repeating event also shows changes to the whole series.
- The **bell** lists what your messages added and decisions in linked conversations. Browser alerts are optional and never show the title.
- **Settings → Backups** saves and restores [your own records](../operations/recovery.md#backups-in-settings).

## Settings

| Tab              | Contents                                                                                                 |
| ---------------- | -------------------------------------------------------------------------------------------------------- |
| **Integrations** | Connected accounts, permissions, import, sync and conflicts                                              |
| **Messages**     | Mailboxes, your phone, how long to keep unlinked messages, OpenAI and the results of the last seven days |
| **MCP access**   | Your address, connected assistants and your rules for them                                               |
| **Encryption**   | Your key, what it protects and who can read it                                                           |
| **Backups**      | Create, download, upload and restore                                                                     |
| **Privacy**      | The [statement](../security/privacy.md) and account removal                                              |
| **Preferences**  | Time zone and theme                                                                                      |

Admins also see [Admin](../operations/admin.md).
