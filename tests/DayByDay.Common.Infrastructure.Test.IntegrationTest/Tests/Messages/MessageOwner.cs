using System.Text;
using DayByDay.Memory.Business.Question.Abstractions;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Messages.Business.Conversation.Gmail;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Simulation;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Messages.Common.Persistence.Keys;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Messages.Dtos.Settings;
using DayByDay.Models.Messages.Dtos.Sms;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// An account holder and what they do, in the words of a test.
internal sealed class MessageOwner(MessageHarness app, Guid id)
{
    // What the messages that only add somebody to the list are about.
    private string? first;

    public Guid Id => id;

    // The key that everything of theirs is encrypted with from now on.
    public Task<bool> NewKey() => app.As<IEncryptionService, bool>(id, service => service.ChangeKey(default));

    // Their messages, whatever the channel.
    public Task<T> Do<T>(Func<IMessagesService, Task<T>> act, string? agent = null, params string[] scopes) =>
        app.As(id, act, agent, scopes);

    public Task<MessageStatusDto> Messages() => Do(service => service.Status(default));

    // What the bell shows, the newest first.
    public Task<MessageNotificationDto[]> Bell() => Do(service => service.Notifications(default));

    // ---- their phone ----

    public Task<T> Phone<T>(Func<ISmsService, Task<T>> act, string? agent = null) => app.As(id, act, agent);

    public Task<SmsStatusDto> Status() => Phone(service => service.Status(default));

    public async Task<Guid> Ask(string number) =>
        await Phone(service => service.StartVerification(new(number, true, SmsNotice.Version), default));

    public Task<bool> Prove(Guid verification, string code = SimulatedSms.Code) =>
        Phone(service => service.CheckVerification(verification, new(code, MessageHarness.Zone), default));

    // Verifies a phone and agrees to everything, as the page does in two steps.
    public async Task Connect(string number, string code = SimulatedSms.Code)
    {
        Assert.True(await Prove(await Ask(number), code));
        await Choose(settings => settings);
    }

    // Every choice is on unless the test changes it. The responsibility stays as it is.
    public async Task Choose(Func<SmsSettingsRequestDto, SmsSettingsRequestDto> change)
    {
        var phone = (await Status()).Phone!;
        await Phone(service =>
            service.Configure(
                change(
                    new(
                        phone.Version,
                        phone.Zone,
                        phone.QuietFrom,
                        phone.QuietTo,
                        phone.LeadMinutes,
                        phone.DayTime,
                        "Ana Sample",
                        true,
                        true,
                        true,
                        true,
                        phone.ResponsibleSinceUtc != null,
                        false,
                        SmsNotice.Version
                    )
                ),
                default
            )
        );
    }

    // ---- their mailboxes ----

    public Task<T> Email<T>(
        Func<IMailboxService, Task<T>> act,
        string? agent = null,
        params string[] scopes
    ) => app.As(id, act, agent, scopes);

    public Guid Account(string address = Address) => MailboxIds.Of(id, Provider(address), address);

    private static string Provider(string address) =>
        address.EndsWith(Postbox.Domain, StringComparison.Ordinal)
            ? Postbox.ProviderId
            : GmailProvider.ProviderId;

    // The address of an account that the test does not name.
    public const string Address = "ana@example.test";

    // Connects a mailbox at the fake Gmail, or at Postbox when the address is one of its own. With keep the user agrees that
    // new mail is saved here, and the first look has been taken, so everything that comes from now on is new.
    public async Task<FakeMailbox> Mailbox(string address = Address, bool manage = true, bool keep = true)
    {
        var provider = Provider(address);
        var mailbox =
            provider == Postbox.ProviderId ? app.Postbox.Mailbox(address) : app.Gmail.Mailbox(address);
        app.Connections.Connect(id, provider, address, manage, mailbox.Token);
        if (keep)
        {
            await Keep(address);
            await app.Tick();
        }
        return mailbox;
    }

    public Task<bool> Keep(string address = Address, bool on = true) =>
        Email(service =>
            service.Keep(Account(address), new(on, on ? MessageNotices.Keeping : null), default)
        );

    // What the page shows about one account.
    public async Task<MessageAccountStatusDto> Shown(string address = Address) =>
        (await Messages()).Accounts.Single(item => item.Account.Id == Account(address));

    // An email that they write in DayByDay.
    public Task<MessageSendResultDto> SendEmail(EmailSendRequestDto request, string? approval = null) =>
        Do(service => service.SendMessage(new(request, Approval: approval), default));

    public async Task<EmailPreviewDto> PreviewEmail(EmailSendRequestDto request) =>
        (await Do(service => service.Preview(new(request), default))).Email!;

    // The conversation that holds a message of the mailbox.
    public async Task<MessageThreadDto> Thread(FakeMail mail)
    {
        await using var db = app.Db(id);
        var found = await db
            .Emails.Where(row => row.ExternalId == mail.Id)
            .Join(db.Messages, row => row.Id, message => message.Id, (_, message) => message.ConversationId)
            .SingleAsync();
        return await Thread(found!.Value);
    }

    // A message of the mailbox as it is shown here, or null when it was left out. With several mailboxes its address says which
    // one is meant, because their messages have the same IDs.
    public async Task<MessageDto?> Message(FakeMail mail, string? address = null)
    {
        var account = address == null ? (Guid?)null : Account(address);
        await using var db = app.Db(id);
        var found = await db
            .Emails.Where(row => row.ExternalId == mail.Id && (account == null || row.MailboxId == account))
            .Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync();
        return found is { } message ? await Do(service => service.Message(message, default)) : null;
    }

    // What became of a message of the mailbox when it was read, also when it was left out. Null while nobody saw it.
    public async Task<string?> Taken(FakeMail mail, string address = Address)
    {
        var account = Account(address).ToString("N");
        await using var db = app.Db(id);
        return await db
            .Receipts.Where(row => row.Account == account && row.ExternalId == mail.Id)
            .Select(row => row.State == ReceiptEntry.Done ? row.Outcome : row.State)
            .SingleOrDefaultAsync();
    }

    // ---- their tasks and events ----

    public Task<string> Event(
        string title,
        DateTimeOffset start,
        int minutes = 60,
        string recurrence = "none"
    ) =>
        app.As<ICalendarService, string>(id, service =>
            service.Create(
                new(
                    Guid.NewGuid().ToString("N"),
                    title,
                    "",
                    MessageHarness.Zone,
                    StartUtc: start,
                    EndUtc: start.AddMinutes(minutes),
                    Recurrence: recurrence
                ),
                default
            )
        );

    public Task<CalendarEventDto> Event(string eventId) =>
        app.As<ICalendarService, CalendarEventDto>(id, service => service.Get(eventId, default));

    public async Task Change(string eventId, Func<CalendarUpdateRequestDto, CalendarUpdateRequestDto> change)
    {
        var item = await Event(eventId);
        await app.As<ICalendarService, string>(id, service =>
            service.Update(
                eventId,
                change(
                    new(
                        item.Etag,
                        item.Id,
                        item.Title,
                        item.Description,
                        MessageHarness.Zone,
                        StartUtc: item.StartUtc,
                        EndUtc: item.EndUtc
                    )
                ),
                default
            )
        );
    }

    // Their events with this title in the next weeks.
    public async Task<CalendarEventDto[]> Events(string title) =>
        [
            .. (
                await app.As<ICalendarService, CalendarQueryPageDto>(id, service =>
                    service.Search(new(new(2026, 12, 20), new(2027, 2, 10), MessageHarness.Zone), default)
                )
            ).Events.Where(item => item.Title == title),
        ];

    public async Task<TaskDto[]> Todos() =>
        [
            .. (
                await app.As<ITasksService, TaskQueryPageDto>(id, service =>
                    service.Search(new(Limit: 100), default)
                )
            ).Tasks.Cast<TaskDto>(),
        ];

    // Takes back what was changed last in the planner.
    public Task<UndoResultDto> Undo() =>
        app.As<IRecordHistoryService, UndoResultDto>(id, service => service.Undo(null, null, null, default));

    public async Task DeleteEvent(string eventId)
    {
        var item = await Event(eventId);
        await app.As<ICalendarService, bool>(id, service => service.Delete(item.Id, item.Etag, default));
    }

    public Task<string> Todo(string title, DateOnly? due = null, string? recurrence = null) =>
        app.As<ITasksService, string>(id, service =>
            service.Create(new("@default", title, "", due, false, Recurrence: recurrence), default)
        );

    public Task<TaskDto> Todo(string taskId) =>
        app.As<ITasksService, TaskDto>(id, service => service.Find(taskId, default));

    public Task Remind(
        string kind,
        string itemId,
        int? lead = null,
        bool on = true,
        string channel = MessageChannels.Sms
    ) => Do(service => service.SetReminder(kind, itemId, new(on, lead, channel), default));

    // Takes the responsibility for texting people who agreed to nothing.
    public Task Answers() => Choose(settings => settings with { Responsibility = true });

    // A file of a task, an event or a question.
    public Task<string> File(string kind, string itemId, string name, string text, string? type = null) =>
        File(kind, itemId, name, Encoding.UTF8.GetBytes(text), type);

    public Task<string> File(string kind, string itemId, string name, byte[] content, string? type = null) =>
        app.As<IAttachmentService, string>(id, service =>
            service.Add(
                kind,
                itemId,
                new(name, type, ContentBase64: Convert.ToBase64String(content)),
                default
            )
        );

    public Task<Guid> Question(string question, string answer) =>
        app.As<IQuestionService, Guid>(id, service =>
            service.Create(new(question, answer, ["Sample"]), "web", default)
        );

    // ---- what OpenAI may do ----

    public Task<MessageAiDto> Ai() =>
        app.As<IMessageSettingsService, MessageAiDto>(id, service => service.Ai(default));

    // The choices for one account, a channel or everything. The first account of the channel is meant when none is named.
    public async Task<MessageAiScopeDto> Ai(string channel, bool account = true) =>
        (await Ai()).Scopes.First(scope => scope.Channel == channel && scope.AccountId != null == account);

    public async Task<MessageAiScopeDto> Ai(Guid account) =>
        (await Ai()).Scopes.Single(scope => scope.AccountId == account);

    // The same for one of several accounts.
    public async Task Allow(Func<MessageAiRequestDto, MessageAiRequestDto> change, Guid account)
    {
        var request = change(MessageAi.Same(await Ai(account)) with { Allowed = true });
        await app.As<IMessageSettingsService, bool>(id, service => service.ChangeAi(request, default));
    }

    // What the user saves in the settings. For an account it includes the agreement that OpenAI reads its messages.
    public async Task Allow(
        Func<MessageAiRequestDto, MessageAiRequestDto> change,
        string channel = MessageChannels.Sms,
        bool account = true
    )
    {
        var request = change(MessageAi.Same(await Ai(channel, account)) with { Allowed = account });
        await app.As<IMessageSettingsService, bool>(id, service => service.ChangeAi(request, default));
    }

    // Lets OpenAI read replies in a person's own words and act on them.
    public Task Reads(bool on = true, string channel = MessageChannels.Sms) =>
        Allow(
            settings =>
                settings with
                {
                    Replies = on,
                    Matching = on,
                    Confirmations = on,
                    Actions = on,
                    Relay = on,
                },
            channel
        );

    // Lets OpenAI also add tasks and events from messages and link the conversations to those that exist. An email says so
    // with the bell.
    public async Task Sorts(string channel = MessageChannels.Sms, string creation = PreferenceEntry.Automatic)
    {
        await Reads(channel: channel);
        await Allow(
            settings =>
                settings with
                {
                    Sorting = true,
                    Creation = creation,
                    Linking = true,
                    Suggestions = true,
                    Notices = channel == MessageChannels.Email,
                    Zone = channel == MessageChannels.Email ? MessageHarness.Zone : settings.Zone,
                },
            channel
        );
    }

    // ---- the people they text ----

    // Somebody joins the list with a message to them. This one goes again, because the tests write their own.
    public async Task<Guid> Guest(string? name, string number, string? language = null)
    {
        first ??= await Event("First contact", app.Clock.Now.AddDays(1));
        var draft = await Draft(
            new(ConversationEntry.Event, first, "", Number: number, Name: name, Language: language)
        );
        await Do(service => service.DeleteDraft(new(draft.Id), default));
        return draft.ParticipantId;
    }

    // Somebody whose number the user found, such as in a job posting. A name is not needed.
    public Task<Guid> Stranger(string number, string? language = null) => Guest(null, number, language);

    public async Task<MessageParticipantDto> Person(Guid guest) =>
        (await Status()).Participants.Single(item => item.Id == guest);

    public Task<Guid> Agreed(Guid guest, bool granted = true, DateTimeOffset? at = null) =>
        Phone(service =>
            service.RecordConsent(
                guest,
                new(
                    granted,
                    ConsentEntry.Email,
                    at ?? app.Clock.Now,
                    "Synthetic email of today",
                    SmsNotice.Version
                ),
                default
            )
        );

    // A person who agreed in writing to messages about appointments.
    public async Task<Guid> Friend(string name, string number, string language = "en")
    {
        var guest = await Guest(name, number, language);
        await Agreed(guest);
        return guest;
    }

    // A text message that waits, with the person who gets it and what it would say.
    public sealed record SmsDraft(
        Guid Id,
        Guid ThreadId,
        Guid ParticipantId,
        int Version,
        SmsPreviewResultDto Preview
    );

    // A text message that was approved.
    public sealed record SmsSent(Guid MessageId, Guid ThreadId, string State, SmsPreviewResultDto Message);

    private static SmsDraft Written(MessageDraftResultDto draft) =>
        new(draft.Id, draft.ThreadId, draft.ParticipantId!.Value, draft.Version, draft.Preview!.Sms!);

    public async Task<SmsDraft> Draft(SmsDraftRequestDto request, string? agent = null) =>
        Written(await Do(service => service.CreateDraft(new(Sms: request), default), agent));

    public async Task<SmsDraft> Redraft(Guid draft, SmsDraftUpdateRequestDto request, string? agent = null) =>
        Written(await Do(service => service.UpdateDraft(new(draft), new(Sms: request), default), agent));

    public async Task<SmsDraft> Saved(Guid draft)
    {
        var saved = await Do(service => service.Draft(draft, default));
        var guest = (await Thread(saved.ThreadId)).Thread.ParticipantId;
        return Written(new(saved.Id, saved.ThreadId, guest, saved.Version, saved.Preview));
    }

    public async Task<SmsSent> Send(Guid draft, string? approval, string? agent = null) =>
        Of(await Do(service => service.SendDraft(new(draft), new(approval), default), agent));

    public async Task<SmsPreviewResultDto> Preview(SmsPreviewRequestDto request) =>
        (await Do(service => service.Preview(new(Sms: request), default))).Sms!;

    public async Task<SmsSent> Reply(
        Guid thread,
        string text,
        string? approval = null,
        string? agent = null
    ) =>
        Of(
            await Do(
                service => service.Reply(new(ThreadId: thread), new(text, Approval: approval), default),
                agent
            )
        );

    private static SmsSent Of(MessageSendResultDto sent) =>
        new(sent.MessageId!.Value, sent.ThreadId!.Value, sent.State, sent.Message!.Sms!);

    // Writes, looks at the preview and approves it.
    public async Task<SmsSent> Invite(string eventId, Guid guest, string text = "", bool title = false)
    {
        var draft = await Draft(new(ConversationEntry.Event, eventId, text, guest, IncludeTitle: title));
        return await Send(draft.Id, draft.Preview.Approval);
    }

    // Approves an answer in a conversation after reading its preview.
    public async Task<SmsSent> Answer(Guid thread, string text)
    {
        var preview = await Preview(new(ThreadId: thread, Text: text));
        return await Reply(thread, text, preview.Approval);
    }

    // A text message to the service number in simulation, from their own phone or from a participant's.
    public Task Says(string text, Guid? guest = null) =>
        Phone(service => service.Simulate(new(text, guest), default));

    // A text message to the service number in simulation from somebody whom they never texted.
    public Task Hears(string from, string text) =>
        Phone(service => service.Simulate(new(text, Number: from), default));

    public Task<MessageThreadDto> Thread(Guid thread) => Do(service => service.Thread(thread, 0, default));

    public Task<MessageThreadPageDto> Threads(MessageThreadQueryDto? query = null) =>
        Do(service => service.Threads(query ?? new(), default));

    // Links a conversation to one more task or event, or takes the link away.
    public Task<bool> Link(Guid thread, string kind, string itemId, bool linked = true) =>
        Do(service => service.LinkThread(thread, kind, itemId, new(linked), default));

    public async Task<MessageDto[]> Reviews() => (await Do(service => service.Reviews(0, 50, default))).Items;

    // Why their texts did nothing, newest first, whether the text waits in a conversation or by itself.
    public async Task<string[]> Reasons()
    {
        var messages = (await Reviews()).ToList();
        foreach (var thread in (await Threads(new(NeedsReview: true))).Items)
        {
            messages.AddRange((await Thread(thread.Id)).Messages.Where(message => message.NeedsReview));
        }
        return
        [
            .. messages.OrderByDescending(message => message.CreatedUtc).Select(message => message.Reason!),
        ];
    }

    public Task<MessageHarness.Letter[]> Letters() => app.Letters(id);

    // The last message to this phone.
    public async Task<MessageHarness.Letter> Last(string number) =>
        (await Letters()).Last(item => item.To == number);

    // Who did what, newest first, as "action outcome".
    public async Task<string[]> Actions() => [.. (await app.Activity(id)).Items.Select(item => item.Action)];
}
