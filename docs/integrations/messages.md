# Messages

**Messages** brings the email and the text messages of a person together. A conversation shows what was written, what DayByDay did with each message and which tasks and events it is about. One channel is enough: email needs no phone, text messages need no mailbox, and neither needs OpenAI.

| To                                                   | Read                                                      |
| ---------------------------------------------------- | --------------------------------------------------------- |
| Connect a mailbox, sort its email, attach files      | [Email](email.md)                                         |
| Connect a phone, get reminders by SMS, text a person | [Text messages](sms.md)                                   |
| Let an assistant read and write messages             | [MCP](mcp.md#messages)                                    |
| Set the model, and see its limits and errors         | [OpenAI](openai.md)                                       |
| See what leaves DayByDay and what is kept            | [Privacy](../security/privacy.md)                         |
| Update an installation from before Messages          | [Update to Messages](../operations/update-to-messages.md) |

## Channels and accounts

SMS and email are channels. Twilio and Gmail are the providers that carry them today. Every conversation belongs to one account of one channel, and an answer goes out from that account to the people of that conversation. DayByDay never changes the channel, the account or a recipient by itself. It never joins two conversations because of a name, a subject or a person that they share.

| Channel | An account is                                                           | Connect it under                                                          |
| ------- | ----------------------------------------------------------------------- | ------------------------------------------------------------------------- |
| Email   | A mailbox. A person has one for each provider                           | **Settings → Integrations** ([permissions](README.md#connect-an-account)) |
| SMS     | The phone of the person with the service number that an admin gave them | **Settings → Messages → SMS**                                             |

What an account can do depends on its provider, on what the person allowed there and on the installation. The page shows only what works. `GET /api/messages`, and `messages_status` for an assistant, name the rest with the reason: `unsupported`, `disconnected`, `permission`, `not_allowed` or `not_set_up`. The server checks it again for every request, and refuses what an account cannot do (`message_unsupported`) before anything is sent.

**Settings → Messages** holds everything else: the accounts, what is saved, the phone, the [choices for OpenAI](#let-openai-help) and what came of the messages of the last seven days.

## What is saved

DayByDay keeps its own copy of a conversation in the database. The mailbox stays the place where email lives: its folders, labels and files are read there when somebody opens them, and nothing that happens here deletes an email for good.

| Message                                                    | What is saved here                                                                                                   |
| ---------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------- |
| A text to or from the service number                       | The whole text. A picture or a file is never opened                                                                  |
| An email or a draft written in DayByDay or by an assistant | All of it. Its files are kept, encrypted, until it is sent or the draft is deleted                                   |
| New email, with **Save new email** on                      | The text, subject, people and times of what arrives and of what is sent from the mailbox, and the names of its files |
| New email that is sorted and not saved                     | Which email it was and what came of it, without its words                                                            |
| Earlier email                                              | Nothing, until the person [copies it](#copy-earlier-email)                                                           |

- **Saving email is a choice for each mailbox,** under **Settings → Messages**. It starts off, and the page first says what is kept and for how long. It lets OpenAI read nothing, and reading by OpenAI is a choice of its own.
- **Left out** are spam, Trash, email under Promotions, Social and Forums, and email that a filter keeps out of the inbox. An answer in a conversation that is here is saved wherever a filter puts it.
- **Everything that somebody wrote is [encrypted](../security/encryption.md)** with the key of the person, with the names, addresses and subjects. Without a key no message is saved, read or sent (`messages_key_required`).
- **The general limit is `ENV_SMS_KEEP_DAYS` after the last change to a conversation**, 180 days by default for both channels. [Unlinked messages](#unlinked-messages) can expire sooner.

### Copy earlier email

**Copy earlier email** brings what the mailbox received and sent since a day, with the drafts when DayByDay may change mail there. It works in the background, goes on after a restart, and can be cancelled.

It only reads. Nothing changes in the mailbox, OpenAI gets none of it, and no task, event, answer or notice comes of it. At the end each conversation that made a task or an event is linked to it. The page counts what was found, copied, known already, left out and gone from the mailbox, and says why it stopped when it did. Twenty emails that cannot be read end it.

When the provider no longer knows what changed since the last look, for example after weeks without a connection, the account shows `history_expired` and a copy of that time starts by itself.

## Unlinked messages

**Linked only** is on when you open **Messages**. It includes a conversation if any task or event is linked, whether by you or by OpenAI. Turn it off to see all saved conversations and messages awaiting review. You can still search and use the other filters. Showing a message leaves its read status and expiry date alone.

- **Notices.** Only linked conversations count towards the number beside **Messages**. When OpenAI sorts an incoming email or text without a link, DayByDay sends no alert to the bell, browser or phone. A suggestion waiting for your decision does not count as a link.
- **Time to review.** DayByDay deletes each such message and its pending suggestion at the first cleanup after **7 days**. The time starts when OpenAI finishes sorting, including a successful [reprocessing](#reprocess-messages). A newer message in the same conversation has its own deadline. The mailbox keeps the original email.
- **Keep a message.** [Link the conversation](#tasks-and-events-of-a-conversation) before cleanup. DayByDay checks again for links before deleting anything. The general limit still applies to linked conversations, sent messages, drafts and messages whose sorting was skipped or failed. Delivery receipts used to recognize duplicates follow that same limit.
- **Change the time.** Under **Settings → Messages → Accounts → Unlinked messages**, choose **Days to keep unlinked messages** and **Save retention**. Choose a whole number from 1 up to the [general limit](../operations/admin.md#text-messages). It applies to both channels and to messages already saved. Confirm a shorter time before it takes effect.

## Read and answer

**Messages** lists [linked conversations](#unlinked-messages) from every account by default, the last changed first. It filters by channel, account, state, unread and what needs a review, and finds a name, a title or a word. **Drafts** waits beside it.

- **Unread belongs to DayByDay.** The read status, star, archive, spam and Trash of a mailbox are separate buttons on each email. An assistant that reads a message leaves it unread.
- **Write.** An email starts under **Messages** or on a task or an event. With two mailboxes the person chooses the sender. A text starts on a [task or an event](sms.md#text-another-person).
- **Answer.** An answer by email goes to the Reply-To address or to everybody, keeps the subject and the thread, and can quote the original. An answer by text goes to the person of the conversation. Only an email can be [forwarded](email.md#write-from-a-mailbox) or carry files.
- **Read it before it goes.** The page shows the sender, the recipients, the final text, the files and the price of a text. **Send now** sends exactly that. When the text, a recipient, a file or the appointment in it changed since, the page shows it again first. A link to one more task changes nothing about it.
- **Block a person** from the conversation. Nothing that they write is saved or read from then on, their conversations close, and nothing goes to them. They are not told, their email stays in the mailbox, and a `STOP` by text still counts. **Settings → Messages** lists who is blocked.
- **Close or delete.** A closed text conversation stays closed, and the next text begins another one. An email conversation can be opened again, and goes on by itself with the next message. Only an email conversation can be deleted before its time.

### Tasks and events of a conversation

One conversation can be about several tasks and events: the one with which it began, if there was one, and up to 20 more. You link them from either side: **Link a task or event** in a conversation, or **Link a conversation** under **Messages** on a task or an event. Nothing is sent to anybody.

- A conversation names its tasks in green and its events in blue, with the title and the time that they have now, and each name opens its record.
- The first one stays the subject: the time in a message and a confirmation are about it. The one with which you began a text conversation cannot be unlinked. A text conversation that somebody else began has no first one. An email conversation takes its first link for it, and the next one when you take that away.
- When you delete the first one, a conversation that had begun goes on about the oldest one that is linked. A deleted record is back when you undo that.
- One date of a repeating event can be linked, and the whole series cannot. Reminders to yourself stay with their one task or event.

## What an answer can do

A message is data, never an order. Only these answers do something, and only when it is certain what they answer:

| Answer                             | From                                            | Effect                                                                                               |
| ---------------------------------- | ----------------------------------------------- | ---------------------------------------------------------------------------------------------------- |
| `DONE`, or `FAIT` in French        | You, to a reminder                              | Completes the task, if it is a simple one: it does not repeat, has no open step and is not read-only |
| `SNOOZE`, `SNOOZE 45`, or `RAPPEL` | You, to a reminder                              | Repeats the reminder in 30 minutes, or in 5 to 1,440. The deadline or the event does not move        |
| `CONFIRM`, or `CONFIRMER`          | A person whom you wrote to about an appointment | Marks the appointment as confirmed by that person, for the time that they were told last             |
| Other words                        | You or another person                           | Stay in the conversation. With OpenAI they can do [the same and more](#let-openai-help)              |

- **You are known by the route, never by a name.** By text it is your proved phone. By email it is a message sent from your own mailbox, to your own address alone, that answers a reminder of DayByDay. An email that only claims to be from you does nothing, and neither does one of yours that other people get too.
- **Only new words count.** What an email quotes, forwards or carries below a signature is context. A `DONE` in a quoted reminder is not said again.
- **Nobody acts for somebody else.** Another person can confirm for themselves only. For email, the provider must verify their sender domain. A question or an explicit condition such as “only if” cannot confirm the appointment. What they ask for stays a question, whatever it looks like.
- **In doubt nothing happens.** The message waits under **Messages** with the reason, and the person decides there.

## Let OpenAI help

Everything here is off until the person turns it on under **Settings → Messages → AI**, and it is the same for every account of every provider. OpenAI only points to an answer. DayByDay checks it as if the person had chosen it, and never sends words that OpenAI wrote.

| Choice                      | What it adds                                                                                                     | It also needs                                                 |
| --------------------------- | ---------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------- |
| **Understand replies**      | OpenAI reads an answer that is no clear command. By itself this changes and sends nothing                        | For email, that it is saved                                   |
| **Find the conversation**   | It picks the right one of several conversations or reminders, or none                                            | Understand replies                                            |
| **Recognize confirmations** | A clear yes of a person to the present time counts as `CONFIRM`. A yes with a condition does not                 | Understand replies                                            |
| **Act on my reminders**     | "Paid it" completes the task, and "again in two hours" repeats the reminder                                      | Understand replies                                            |
| **Pass on my words**        | "Tell Sam that 3 pm works" sends Sam exactly the words that stand in your message, without asking again          | Understand replies                                            |
| **Sort messages**           | OpenAI looks for tasks and events in what arrives, also from people you do not know. By itself this adds nothing | For texts, Understand replies                                 |
| **Add tasks and events**    | **Review first** shows each one before it is added. **Automatic** adds it at once, and you can undo it           | Sort messages. For email, Review first needs that it is saved |
| **Link to what I have**     | A message about a task or an event that exists is linked to it                                                   | Sort messages. For email, that it is saved                    |
| **Suggest changes**         | A new time, date, place or note stands beside the present one. Nothing changes until you choose **Apply change** | Sort messages. For email, that it is saved                    |

An appointment that moves is a change of the event you have, so it is suggested and makes no second event. A suggestion shows the values of now. When the record changed meanwhile, you look again, and a record that is read-only or deleted is left alone. What OpenAI added or you applied can be undone like every other change.

### Choose for everything, a channel or an account

- **The closest choice counts:** the one of the account, then the one of its channel, then the personal one. The page says beside each choice where it comes from and what it comes to: On, Off, Paused, Needs your permission, Not available, Held back or Limit reached, with the reason.
- **The permission is always for one account.** Until you allow OpenAI for an account, no choice does anything there, so a new account never gets one by itself. A permission from before Messages covers what it covered then, and new uses ask for it again.
- **Pause** stops an account, a channel or everything, and keeps every choice. It also counts for messages that wait already: DayByDay looks at the choices before it asks OpenAI, and again before anything happens.
- A choice can also name the list for new tasks, the time zone in which dates of an email are read, and whether the bell tells you about what was added. Until you choose one, the zone is Vancouver's, and texts use the zone of your phone.
- Only you can change this, in your own browser session. No assistant and no admin can.

### What OpenAI gets

The new words of the message, the time and time zone, who wrote it, the last four messages of the conversation, and the titles, times and places of the tasks and events that it can be about. To sort an email it also gets the subject, the visible addresses and the beginning of what the email quotes or forwards.

It never gets files, hidden recipients, a `STOP`, or a code or password that DayByDay recognizes. A text of somebody with a code is not sent at all. In an email and in your own words `[code]` stands in its place, and the person you answer still gets it as you wrote it. Automatic email, such as newsletters and calendar notices, never goes to OpenAI.

The [limits of a day](openai.md#limits) hold for all accounts of a person together, so another account gives nobody more.

### What came of a message

Each message lists its steps: **Arrival**, **What it answers**, **Tasks and events** and **Your decision**. A step has a result, a reason, a time, who did it (a rule, OpenAI, you or an assistant) and the record it changed. This says nothing about the [delivery](#states), which stands on its own.

Turn off **Linked only** to see messages even when OpenAI is off, over its limit or without an answer. A failed or lost request to OpenAI is never retried automatically. **Settings → Messages → Recent activity** counts the results of the last seven days and lists what went wrong, with a link to the message and to the choice that would change it.

### Message processing in Activity

Open a task or event, find its **Activity** and select **View changes**. The same entry is available in **Activity** on the main menu. When an incoming message creates or updates a record, including completing a task, **Message processing** appears alongside the changed fields.

- **Arrival** shows the channel, the saved message ID and whether this was the original arrival or a new run.
- **Reply** shows how DayByDay handled the answer. A reply that completes a task ends the work before sorting.
- **Sorting** shows what OpenAI proposed or created and the setting that allowed it. The entry includes the recorded times in UTC and, for an AI call, the available model, reasoning setting and prompt version.
- **Review** shows whether you approved the change or the rules allowed it without approval. If you decide later, the entry uses the steps saved with the suggestion. An older suggestion can show only the information already recorded.

The steps stay with the encrypted activity entry even after the message expires. They do not copy the message body, prompt or model response. Earlier activity entries stay as they were. When no task or event changes, look at the message or the reprocessing results.

### Reprocess messages

In **Messages**, choose **Reprocess messages** and an account. **Latest received** starts with 10 messages across the account, even when the list is filtered. Choose 1 to 20, or enter saved message IDs or mailbox message IDs, one per line. In a conversation, choose **Reprocess** on a received message and tick any other received messages shown there that you want to include. A message under **Messages to review** opens with its saved ID.

Choose **Reprocess now** to confirm. **Review next page** prepares another selection and waits for a new confirmation. Expand each result to see this run, **Settings used** and **Saved message and previous results**. Keep the dialog open for the report. After an interrupted request, check **Activity** before starting again.

The web app uses the same operation as [`messages_reprocess`](mcp.md#reprocess-messages). Both use the handler behind `POST /api/messages/reprocess` to run the [arrival steps](#how-a-message-travels) again with today's choices. **This can spend OpenAI credit, change the planner and queue a reply.** Only request it when you want those effects. To see what happened before, open the saved message.

Give one `accountId` and its `channel` (`email` or `sms`). Choose one way to select messages.

| Selection    | What runs                                                                                                                         |
| ------------ | --------------------------------------------------------------------------------------------------------------------------------- |
| `messageIds` | 1–20 distinct saved message IDs from this account                                                                                 |
| `remoteIds`  | 1–20 distinct message IDs in this mailbox, for email only                                                                         |
| Neither      | The latest 10 received messages, or `limit` from 1 to 20. For another page use `nextPageToken` as `pageToken` on the same account |

Email is read again through the connected provider. The [filters and saving rules](email.md#how-new-email-arrives) still apply. Received mail excludes sent mail and drafts. Text messages come from the saved receipts of the current phone and service number. A control word such as STOP cannot run again. A restore hold or a receipt still in progress prevents execution. A message that first arrives this way uses the same receipt as the worker. The mailbox position and read flags stay where they were.

For each selection, `items` separates `previousOutcomes`, `deliveryState` and `persistedEffect` from the new `stages`. Read `intake`, `reply`, `sorting` and `review` in that order. Each gives the status, reason, actor, times, eligibility, checks, any model and prompt version, proposal, match, target and effect. A skipped stage gives the reason it could not run. `choices` shows each setting's value and source, effective state and any obstacle. The report leaves out bodies, prompts, answers and credentials.

- `modelCalled` means a **fresh** request, including one that failed. The [same daily limits](openai.md#limits) apply. `performed` means the run carried out a reply or planner action, including saving an offer or a draft. A queued reply still has to pass the normal send checks.
- An existing message can pass intake again as `revalidated`. The original outcomes and unread counts stay in place. An action already taken, an open offer or a person's decision cannot be replaced. `already_performed`, `pending_review` and `reviewed` distinguish these cases. Apply or dismiss an offer in the usual way.
- The totals count selections, messages with failures, messages stopped at intake, model calls, actions, records created and messages awaiting review. One failed item leaves the rest of the batch running. The activity entry records the totals. Each new HTTP request asks for a fresh run. For recoverable retries use the [MCP key](mcp.md#reprocess-messages).

## States

| State      | Text message                                                                       | Email                                                  |
| ---------- | ---------------------------------------------------------------------------------- | ------------------------------------------------------ |
| Draft      | It waits for your approval                                                         | The same                                               |
| Pending    | DayByDay has not given it to the provider yet, with the reason why it waits        | The same                                               |
| Accepted   | The provider took it                                                               | The mail service took it. Nothing says that it arrived |
| Sent       | The carrier has it. Nothing says yet that it arrived                               | It is in the sent mail of the mailbox                  |
| Delivered  | The carrier reports that it reached the phone. Nobody can know whether it was read | Never, because no mail service reports it              |
| Failed     | It did not reach the phone, with the reason                                        | It was not sent, or it came back                       |
| Expired    | It could not go out in time, so it was not sent                                    | The same                                               |
| Suppressed | The person opted out, or nothing allows it any more                                | -                                                      |
| Unknown    | The answer of the provider was lost. DayByDay looks it up and never sends it again | The same. It is looked for in the sent mail            |
| Cancelled  | The record, the account or a choice changed first, or you blocked the person       | The same                                               |

A message that was sent cannot be taken back.

## Disconnect, delete and restore

| When                                                        | What happens here                                                                                                                                                                               |
| ----------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| You disconnect a mailbox                                    | What waits is not sent, and nothing new is read. The conversations stay and can be read. **Delete what is saved here** also removes them, with the address and the choices of that mailbox      |
| You connect the same mailbox again                          | It goes on where it stopped, also a copy of earlier email                                                                                                                                       |
| You connect another mailbox                                 | It is another account with its own conversations, and asks for its own choices and permission                                                                                                   |
| You disconnect or replace the phone                         | What waits is cancelled, also for the people you text. The conversations stay                                                                                                                   |
| An email is archived, marked or put in Trash in the mailbox | The conversation stays, and shows it after the next look                                                                                                                                        |
| An email is deleted in the mailbox                          | Its copy here stays and says that it is gone from the mailbox. Its files cannot be opened any more                                                                                              |
| You delete a conversation here                              | The copy, its drafts and links go. The mailbox, the tasks and the events stay. The next message of that thread begins it again, and so does another copy of earlier email                       |
| A backup from Settings is restored                          | It holds the [choices](../operations/recovery.md#backups-in-settings) and no message. What waits is cancelled, text conversations close, confirmations are forgotten, and nothing is sent again |
| The account is removed                                      | Everything here is deleted. The mailbox keeps its email                                                                                                                                         |
| An export is restored elsewhere                             | Nothing is sent, by email or by text, until an admin [releases the installation](../operations/sms.md#after-a-restore)                                                                          |

## How a message travels

1. **What arrives is saved first,** as a receipt that exists once for each person, account and ID of the provider. Only then does the provider get its answer, or does the position in the mailbox move on.
2. **A worker reads the receipts,** one at a time for each person and in their order. It saves the message, then asks: is it an opt-out, a clear command, an answer, something for the planner? Each step is written down before the next one starts, so a restart repeats none of them.
3. **What goes out is an order** with a key that exists once. Just before it is sent, DayByDay looks again at the account, the person, the record, the approval, the time and the limits.
4. **The attempt is saved before the request,** with a random reference that travels with the message. The provider is asked once. A request that it certainly did not take is tried again later. After a lost answer the message is looked for by its reference, and never sent again.
5. **A copy that comes back is recognized.** An email that DayByDay sent appears in the mailbox as new. Its reference shows that it is here already.

The code follows the same line. One [feature](../../dotnet/DayByDay.Messages.Business.Conversation) owns the conversation, the decisions and the effects. Its folders `Email` and `Sms` hold what only one channel has, such as recipients or consent, and `Gmail`, `Twilio` and `Simulation` what only one provider has.

## Add a provider

A provider authenticates, translates and carries. It knows nothing about tasks, choices or OpenAI, so each new one gets every step above without code of its own. It implements only the interfaces for what it can do. The rest is then refused everywhere in the same way.

**For email,** [IEmailProvider](../../dotnet/DayByDay.Messages.Business.Conversation/Email/Mailbox/IEmailProvider.cs) names the service, and the others in that folder add to it:

| Interface         | What it adds                               | Without it                                |
| ----------------- | ------------------------------------------ | ----------------------------------------- |
| `IEmailReader`    | Find and read email and its files          | Nothing is read, copied or searched there |
| `IEmailFeed`      | What changed since a position              | New email is neither saved nor sorted     |
| `IEmailWatch`     | A report as soon as something changes      | DayByDay looks every few minutes          |
| `IEmailSender`    | Send, and find what was sent               | No email, answer or reminder goes out     |
| `IEmailDrafts`    | Drafts in the mailbox                      | Drafts stay in DayByDay only              |
| `IEmailLabels`    | List, make, rename and delete labels       | No labels                                 |
| `IEmailOrganizer` | Read status, star, archive, spam and Trash | The mailbox is not changed from here      |

1. Connect the account with an [IAccountProvider](README.md#add-a-provider) that has the same ID.
2. Implement the interfaces, register the class as `IEmailProvider` and its HTTP client beside [Gmail's](../../dotnet/DayByDay.Messages.Business.Conversation/Extensions/ServiceCollectionExtensions.cs), and map its failures to the codes that the interface names.
3. Add the hosts of its web pages to [providers.ts](../../apps/web/src/platform/providers.ts), so that **Open in the mailbox** works. Everything else in the web app follows from what the account can do.
4. Run the [shared scenarios](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Messages/MessageWorkflowTests.cs) with it. [Postbox](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Messages/Postbox.cs), a made-up service that can do less than Gmail, shows how.

**For text messages,** [ISmsProvider](../../dotnet/DayByDay.Messages.Business.Conversation/Sms/Provider/ISmsProvider.cs) sends, looks up and lists messages, [IPhoneVerifier](../../dotnet/DayByDay.Messages.Business.Conversation/Sms/Provider/IPhoneVerifier.cs) proves a phone, [ISmsSignals](../../dotnet/DayByDay.Messages.Business.Conversation/Sms/Provider/ISmsSignals.cs) checks and reads what the provider reports, and [ISmsSetup](../../dotnet/DayByDay.Messages.Business.Conversation/Sms/Provider/ISmsSetup.cs) says what the host has. An installation has one provider for them, besides the simulation. A send has to say whether the provider took the message, certainly did not, or whether nobody knows.

A new channel implements [IMessageChannel](../../dotnet/DayByDay.Messages.Business.Conversation/Inbound/IMessageChannel.cs), which says who wrote a message and what it can be about.

## Errors

Codes for one channel are in the guides for [email](email.md#errors) and [text messages](sms.md#errors), and those of a model in [OpenAI](openai.md).

| Code                                                                                               | What to do                                                                                                            |
| -------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------- |
| `messages_key_required`                                                                            | [Create the encryption key](../security/encryption.md) first                                                          |
| `message_account_required`                                                                         | Several accounts fit. Name the one to use. `details.choices` lists them                                               |
| `message_account_missing`, `message_account_mismatch`                                              | The account is not here, or the message belongs to another one                                                        |
| `message_unsupported`                                                                              | The provider or the channel cannot do that. Nothing was sent or changed                                               |
| `message_missing`, `message_thread_missing`, `message_draft_missing`                               | It was deleted, or its time was over                                                                                  |
| `message_approval_required`, `message_approval_changed`                                            | Read the message as it is now and approve that text                                                                   |
| `message_draft_sent`, `revision_conflict`                                                          | It was sent or changed meanwhile. Read it again                                                                       |
| `message_draft_limit`, `message_participant_limit`, `message_link_limit`, `message_reminder_limit` | There are as many as DayByDay keeps. Remove one first                                                                 |
| `message_blocked`, with `details.reason`                                                           | You blocked the person, the conversation is closed, or a [rule for texts](sms.md#text-another-person) holds it back   |
| `message_suggestion_closed`, `message_record_missing`                                              | You already decided about it. The task or event was deleted, so undo that or say no                                   |
| `message_first_record`, `message_own_thread`, `message_occurrence_required`                        | The conversation began with this record. Reminders to yourself cannot be linked. Of a repeating event choose one date |
| `message_record_completed`, `message_no_time`                                                      | A reminder needs an open task or an event with a date                                                                 |
| `message_sending`                                                                                  | A message is on its way at this moment. Try again in a minute                                                         |
| `message_notice_changed`                                                                           | The words you agree to have changed. Refresh the page and read them                                                   |
| `message_list_missing`                                                                             | The task list that you chose for new tasks is gone. Choose another one under **Settings → Messages → AI**             |
