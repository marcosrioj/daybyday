# Integrations

DayByDay saves tasks, events and questions in its own database. An integration copies between that database and one external account, or carries the [messages](messages.md) of a mailbox. Google is the only provider today. The structure is the same for any other.

## Connect an account

Open **Settings → Integrations**. Each provider has one card that shows what it offers and what the person allowed.

| Capability        | ID            | What it allows                                        |
| ----------------- | ------------- | ----------------------------------------------------- |
| Tasks             | `tasks`       | Two-way sync of task lists and tasks                  |
| Calendar          | `calendar`    | Two-way sync of the main calendar                     |
| Mail              | `mail`        | Save, read, write and sort [email](email.md)          |
| Mail organization | `mail_manage` | Drafts, labels, stars, archive, read status and Trash |

- Connecting is separate from signing in. A sign-in asks only who the person is. An integration may use a different account from the sign-in.
- A person connects one account for each provider. An account that somebody else already connected is refused with `in-use`.
- Tasks and Calendar are required to connect Google. The mail permissions are optional and can be added later by connecting again. They allow DayByDay to do something and turn nothing on: saving and sorting email are choices under **Settings → Messages**.
- The refresh token is encrypted with `ENV_VAULT_KEY` in `security.integrations`. It is never logged or sent to the browser.
- **Disconnect** deletes the saved access and stops sync and mail. Records and [saved messages](messages.md#disconnect-delete-and-restore) stay in DayByDay, and everything stays at the provider. The permission itself is revoked in the person's account at the provider.
- Connecting a different account later is a fresh start with that account. Records keep their content here, and its mailbox is another account under Messages.

[Text messages](sms.md) need no integration. They connect a phone under **Settings → Messages → SMS**: the number belongs to the installation, and an admin sets them up.

## Two-way sync

Each run reads the provider, applies what changed there, then sends what changed here. A run starts every 15 minutes, soon after a calendar notification, or when someone chooses **Sync now**. Up to `ENV_SYNC_PARALLEL` people sync at once and nobody has two runs at the same time (`sync_busy`). Admins turn sync off for everyone with `ENV_SYNC`.

- **First run.** **Preview import** shows the counts without saving anything. Records that match one already at the provider are linked instead of copied twice. An event made from an email is also linked to an invitation or booking with a similar title and the same start, and takes the provider's version.
- **New records.** Lists are created before tasks and series before their exceptions. A create that got no answer never makes a second copy.
- **Moves.** A task that goes to another list here goes there at the provider too, with its subtasks. A task that becomes a subtask, or stops being one, does the same there. It waits until the provider holds its list and the task it is under.
- **Deletions.** Tasks are deleted at the provider last, so a subtask that left a deleted task stays there. A record that both sides deleted is no conflict. When an undo brings an event back, it comes back at the provider with its guests while the provider still keeps it. Any other record is created there again.
- **What stays here.** Priority, estimates, reminders, checklists, attachments and guests are not sent. Google Tasks has no repeat API, so a repeating task is sent as a plain task and keeps its rule only here. Repeating tasks at Google arrive as plain tasks. Descriptions are cut at 8,192 characters for Google, and the full text stays here.
- **Failures.** A temporary failure retries after 30 seconds, doubling up to six hours. The page shows how many records wait and the last error.
- **Limits.** Records from the provider that exceed the person's [limits](../operations/admin.md#variables) are skipped and counted, and copied when there is room again.

### Links and meetings

What comes from the provider goes to the field made for it. The place and the text of the record stay as they are.

| At the provider                                                                         | In DayByDay                                                   |
| --------------------------------------------------------------------------------------- | ------------------------------------------------------------- |
| The video conference of an event                                                        | **Join the meeting**, the meeting link of the event           |
| A join page of Meet, Zoom, Teams, Webex, GoTo or Jitsi in the place or text of an event | The meeting link, when the event has no conference of its own |
| The page of a task or an event                                                          | **Open in** the provider                                      |
| The email, document or chat that a task comes from                                      | The links of the task                                         |

- A meeting link that someone adds in DayByDay is not sent to the provider and stays when the event changes there. DayByDay never asks a provider to create a meeting.
- Events that were already copied without their link take it once, in the next run. A link that someone then removes stays removed until the event changes at the provider.
- A task that DayByDay sent has no links at the provider, so the links it has here stay.
- Files attached to an event at Google and dial-in numbers are not copied.

### Conflicts

A record that changed on both sides, or that the provider refuses for good, becomes a conflict. Nothing is overwritten. **Settings → Integrations** shows both versions:

- **Keep mine** sends the version from DayByDay.
- **Keep** the provider's version replaces the record here. **Undo last change** brings the earlier text back.
- For a record that no longer exists at the provider, choose whether to send it again or delete it here too.
- One date of a repeating event is a conflict of its own. The other dates stay as they are.
- A task list deleted here that still has tasks at the provider is not deleted there until the person confirms it.

Sync is not part of [MCP](mcp.md). Assistants work on the database, and the next run sends their changes like any other edit.

## Add a provider

A provider is one ID, such as `google`, and up to three classes. The features, the database, the routes and the sync engine stay as they are.

| Interface                                                                                                         | Responsibility                                                 | Google's implementation                                                                                     |
| ----------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------- |
| [IAccountProvider](../../dotnet/DayByDay.Security.Business.Session/Integrations/Abstractions/IAccountProvider.cs) | Sign-in, consent, token refresh and the capabilities it offers | [GoogleAccount](../../dotnet/DayByDay.Api.Host/Google/GoogleAccount.cs)                                     |
| [IPlanningProvider](../../dotnet/DayByDay.Planning.Business.TaskItem/Sync/IPlanningProvider.cs)                   | Read and write task lists, tasks and events                    | [GooglePlanningProvider](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GooglePlanningProvider.cs) |
| [IEmailProvider](messages.md#add-a-provider) and the interfaces beside it                                         | Read, send and organize email, and hear about new messages     | [GmailProvider](../../dotnet/DayByDay.Messages.Business.Conversation/Gmail/GmailProvider.cs)                |

A mail service implements only the interfaces for what it can do. A provider of text messages has [its own](messages.md#add-a-provider).

1. Implement the interfaces the provider needs, with the same lower-case ID. The ID is stored with identities, integrations and linked records, so it never changes. Map the provider's permissions to the four capabilities and its failures to the shared codes named in each interface.
2. Register each class beside Google's in the `ServiceCollectionExtensions` of its project. `SignIn` decides whether people may also sign in with it.
3. Add its client as `ENV_<PROVIDER>_CLIENT_ID` and `ENV_<PROVIDER>_CLIENT_SECRET` to the host, the [command line tool](../../devops/local/docker/cli.py) and [setup](../setup.md). The callback is always `/api/session/<provider>/callback`.
4. In the web app, add the consent page and web links to [providers.ts](../../apps/web/src/platform/providers.ts) and the branded button to [sign-in.tsx](../../apps/web/src/domains/settings/sign-in.tsx). The Integrations page lists the provider by itself.
5. Test it with a synthetic HTTP handler, as the Google tests do. The [sync engine tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Planning/SyncEngineTests.cs) show a provider kept in memory.

An identity belongs to one provider. When someone signs in through a second provider with an address that already has an account, DayByDay refuses the sign-in instead of joining the accounts, because an address alone does not prove that it is the same person. Joining accounts needs its own confirmed step when the second provider arrives.
