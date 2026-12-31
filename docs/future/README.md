# Remaining work

Only what is open. Cross an item off in the change that closes it. The [verification record](../verification.md) says what was checked.

## Checks that need a real account, device or network

- **Google.** Sign in, connect with and without each mail permission, sync both ways, move a task to another list and under another task on each side, undo a deletion that was already sent, resolve conflicts, find the join links of Meet, Zoom and Teams events, delete a list, receive a calendar notification, and disconnect, with two disposable accounts. Every automated check uses synthetic answers.
- **Google's app verification.** Publish the app and complete the review of the restricted mail scopes. Until then only listed test users can connect.
- **Email.** With disposable mailboxes: Pub/Sub delivery through the tunnel for two of them, renewal of the watch, a copy of some thousands of earlier messages with the limits that Gmail sets, how other mail programs show an answer, a forward and a draft that was changed on both sides, newsletters and calendar notices that must be left alone, a delivery problem, and an answer to a reminder from a phone.
- **OpenAI with email.** The quality, languages, time and cost of sorting and of understanding answers with the chosen model, also with long quotes and signatures, and how it treats advertising and tricks.
- **Text messages.** Only the code that proves a phone and a reminder reached a real phone, and one answer came back. No real model has read a text with the present instructions: how often it understands a reply, or finds the right task, event or change in a text of anybody, how it treats advertising and tricks, in which languages, how long it takes and what it costs. Still open are a legal check of the consent, of texting [without it](../integrations/sms.md#on-your-own-responsibility) and of both texts, and the [pilot with two phones](../operations/sms.md#pilot-with-two-phones). Only the pilot shows delivery and filtering by Canadian carriers, delays and the order of long texts, French accents, the opt-out answers of Twilio in both languages, a repeated webhook after an outage, the price that Twilio reports, and what the carriers charge.
- **MCP.** Connect a real assistant at a personal address: discovery, registration, approval with and without sending and deleting email, renewal after 15 minutes and disconnection.
- **Central memory.** With ChatGPT, Claude and Codex on a disposable account, and without naming DayByDay: ask about the week, mention a dated commitment, state a lasting preference, contradict a saved answer, continue in one assistant the work started in another, and ask it not to keep something. Note which client shows the form and keeps the instructions whole.
- **Tunnel.** Both public hostnames from another network, a file of the largest size from the browser, and the address headers that the real connector sends.
- **Devices.** A real phone, macOS with Docker Desktop, browser alerts and a screen reader.
- **Quotas.** Provider quotas with many people syncing at once.

## Known limits

- Email works with Gmail only, and with one mailbox for each person. A second one needs another [provider](../integrations/messages.md#add-a-provider), which is shown with made-up ones in the tests.
- Email from before **Save new email**, or from a time when nothing was saved or sorted, comes only with **Copy earlier email**, and what somebody deleted from the mailbox does not come at all. After about a week without a look Gmail no longer says what changed, and DayByDay copies that time instead.
- What somebody changes in the mailbox about an email that is saved here shows with the next look: read status, star, archive, spam, Trash and deletion.
- Searching **Messages** opens the texts of the person in memory, like a search of the questions.
- Text messages work with one provider, SMS and Canadian numbers only, and with one number for each person. An admin records the registration and the opt-out answers by hand, because DayByDay cannot read them at Twilio. Carrier fees stay estimates until an admin enters the invoice.
- The area codes of Canada are a list in [PhoneRules](../../dotnet/DayByDay.Messages.Business.Conversation/Sms/BusinessRules/PhoneRules.cs), with the dates of the three that start in 2027 and 2028. A code that is approved later needs a new version of DayByDay.
- One process serves everyone. The [list of process state](../architecture/README.md#state-kept-in-the-process) is the work for several servers. It starts with sessions and database locks for each person.
- Two providers for one person need a confirmed step to [join accounts](../integrations/README.md#add-a-provider). Today an existing address is refused.
- The web app loads all tasks at once. Beyond about 20,000 it should move to the search routes.
- A backup is decoded in memory and holds at most 32 MiB.
- There is no limit on the total size of attachments and no automatic removal of unused files.
- The [installation key](../security/encryption.md#keep-the-installation-key) cannot be changed in place. A new one needs a new installation and a restore by each person. A command would encrypt again the key of every person, the key of every saved backup and the access to connected accounts, and touch no question.
- Tasks, events, tags and attachments are not [encrypted](../security/encryption.md#what-is-encrypted) for each person.
- The [image scans](../verification.md#local-security-checks) reported high and critical vulnerabilities in the PostgreSQL and storage images. Review the affected packages and rebuild with updated dependencies.
- MinIO gets no upstream fixes. Choose a maintained store before publishing an installation.
- Admins have no audit page for each other's changes. Each one is recorded in the activity of the admin who made it.
