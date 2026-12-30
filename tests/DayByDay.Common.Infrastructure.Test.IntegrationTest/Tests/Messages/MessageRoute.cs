using System.Text.Json;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// One way in which a message reaches the user: a text message, an email in Gmail, or an email of a service with fewer
// abilities. What a message means and does is decided by the same steps for all of them, so the same scenario runs over each
// one. The user of a way of email has no phone, and that installation sends no text messages.
internal abstract class MessageRoute(MessageHarness app, MessageOwner owner) : IAsyncDisposable
{
    public const string Sms = "sms";
    public const string Gmail = "gmail";
    public const string OtherMail = "postbox";

    public MessageHarness App => app;
    public MessageOwner Owner => owner;

    public abstract string Channel { get; }

    // How sorting says that a message is nothing for the planner.
    protected abstract string Nothing { get; }

    public static async Task<MessageRoute> Start(PlanningDatabase database, string way)
    {
        if (way == Sms)
        {
            var phones = await MessageHarness.Start(database);
            return new SmsRoute(phones, await phones.Owner(SmsRoute.Phone));
        }
        var app = await MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);
        var owner = app.User();
        var address = way == Gmail ? MessageOwner.Address : "ana" + Postbox.Domain;
        return new EmailRoute(app, owner, await owner.Mailbox(address));
    }

    public ValueTask DisposeAsync() => app.DisposeAsync();

    // ---- what happens ----

    // The user writes to a person about a task or an event, which begins a conversation.
    public abstract Task<Guid> Writes(
        string person,
        string kind,
        string itemId,
        string text = "Will you come?"
    );

    // The person answers there.
    public abstract Task Answers(Guid thread, string person, string text);

    // Somebody writes who has no conversation with the user.
    public abstract Task Hears(string person, string text);

    // The user answers the last reminder that they got.
    public abstract Task Says(string text);

    // What went out to a person, oldest first.
    public abstract Task<string[]> Told(string person);

    // How many reminders the user got.
    public abstract Task<int> Reminders();

    // A task with a reminder that the user gets now.
    public async Task<string> Chore(string title)
    {
        var id = await owner.Todo(title, new(2026, 12, 28));
        var task = await owner.Todo(id);
        await app.As<ITasksService, string>(owner.Id, service =>
            service.Update(
                id,
                new TaskUpdateRequestDto(
                    task.Etag,
                    task.ListId,
                    title,
                    "",
                    task.DueDate,
                    false,
                    Reminders: [new TaskReminderDto(app.Clock.Now.AddMinutes(1))]
                ),
                default
            )
        );
        await owner.Remind(ConversationEntry.Task, id, channel: Channel);
        await app.Pass(TimeSpan.FromMinutes(2));
        return id;
    }

    // The last message that came in, wherever it is.
    public async Task<MessageDto> Last()
    {
        var found = new List<MessageDto>();
        foreach (var thread in (await owner.Threads(new(Limit: 50))).Items)
        {
            found.AddRange((await owner.Thread(thread.Id)).Messages);
        }
        found.AddRange(await owner.Reviews());
        return found
            .Where(message => message.Direction == MessageEntry.In)
            .MaxBy(message => message.CreatedUtc)!;
    }

    // Why the last message did nothing, or null.
    public async Task<string?> Reason(string stage) => (await Step(stage)).Reason;

    public async Task<MessageOutcomeDto> Step(string stage) =>
        (await Last()).Outcomes.Single(step => step.Stage == stage);

    // ---- what OpenAI answers ----

    // How it understands the next reply. Entry is a part of the line in the list that it points to.
    public void Understands(string action, string? entry = null, int? minutes = null, string? words = null) =>
        app.OpenAi.Answers.Enqueue(prompt =>
            JsonSerializer.Serialize(
                new
                {
                    action,
                    entry = Number(prompt.Input, entry),
                    minutes,
                    words,
                }
            )
        );

    // What it says that the next message means for the planner. Without a decision that is nothing.
    public void Decides(
        string? decision = null,
        string? entry = null,
        string title = "",
        string notes = "",
        string? date = null,
        string? start = null,
        string? end = null,
        string? location = null,
        string? preparation = null
    ) =>
        app.OpenAi.Answers.Enqueue(prompt =>
            JsonSerializer.Serialize(
                new
                {
                    decision = decision ?? Nothing,
                    entry = Number(prompt.Input, entry),
                    reason = "Synthetic reason.",
                    title,
                    notes,
                    preparation,
                    date,
                    start_time = start,
                    end_time = end,
                    location,
                }
            )
        );

    // The number of the first entry of a list that names something.
    private static int? Number(string input, string? entry) =>
        entry == null
            ? null
            : int.Parse(
                Regex
                    .Match(input, $@"^(?<number>\d+)\. .*{Regex.Escape(entry)}", RegexOptions.Multiline)
                    .Groups["number"]
                    .Value,
                System.Globalization.CultureInfo.InvariantCulture
            );
}

// Text messages in simulation. Only the phone says who writes.
internal sealed class SmsRoute(MessageHarness app, MessageOwner owner) : MessageRoute(app, owner)
{
    public const string Phone = "+14165550110";

    private readonly Dictionary<string, Guid> guests = [];
    private readonly Dictionary<string, string> numbers = [];

    public override string Channel => MessageChannels.Sms;

    protected override string Nothing => "none";

    private string Number(string person) =>
        numbers.TryGetValue(person, out var known)
            ? known
            : numbers[person] = $"+1514555{120 + numbers.Count:0000}";

    public override async Task<Guid> Writes(string person, string kind, string itemId, string text)
    {
        if (!guests.TryGetValue(person, out var guest))
        {
            guests[person] = guest = await Owner.Friend($"{person} Guest", Number(person));
        }
        var draft = await Owner.Draft(new(kind, itemId, text, guest));
        var sent = await Owner.Send(draft.Id, draft.Preview.Approval);
        await App.Settle();
        return sent.ThreadId;
    }

    public override async Task Answers(Guid thread, string person, string text)
    {
        await Owner.Says(text, guests[person]);
        await App.Settle();
    }

    public override async Task Hears(string person, string text)
    {
        await Owner.Hears(Number(person), text);
        await App.Settle();
    }

    public override async Task Says(string text)
    {
        await Owner.Says(text);
        await App.Settle();
    }

    public override async Task<string[]> Told(string person) =>
        [.. (await Owner.Letters()).Where(item => item.To == Number(person)).Select(item => item.Text)];

    public override async Task<int> Reminders() =>
        (await Owner.Letters()).Count(item => item.Kind == MessageEntry.Reminder);
}

// Email of one mailbox. The people write with programs of their own, and so does the user when they answer a reminder.
internal sealed class EmailRoute(MessageHarness app, MessageOwner owner, FakeMailbox mailbox)
    : MessageRoute(app, owner)
{
    public FakeMailbox Mailbox => mailbox;

    public override string Channel => MessageChannels.Email;

    protected override string Nothing => "ignore";

    private static string Address(string person) => $"{person.ToLowerInvariant()}@example.test";

    public override async Task<Guid> Writes(string person, string kind, string itemId, string text)
    {
        var sent = await Owner.SendEmail(
            new([Address(person)], $"About {itemId[..4]}", text, ItemKind: kind, ItemId: itemId)
        );
        await App.Look();
        return sent.ThreadId!.Value;
    }

    public override async Task Answers(Guid thread, string person, string text)
    {
        var remote = (await Owner.Thread(thread)).Messages[^1].Email!.RemoteThreadId!;
        var last = mailbox.Thread(remote)[^1];
        mailbox.Receives($"{person} Guest <{Address(person)}>", $"Re: {last.Subject}", text, last);
        await App.Look();
    }

    public override async Task Hears(string person, string text)
    {
        mailbox.Receives($"{person} Guest <{Address(person)}>", "A question", text);
        await App.Look();
    }

    public override async Task Says(string text)
    {
        var reminder = mailbox.Sent.Last(IsReminder);
        mailbox.Writes(mailbox.Address, $"Re: {reminder.Subject}", text, reminder);
        await App.Look();
    }

    public override Task<string[]> Told(string person) =>
        Task.FromResult<string[]>([
            .. mailbox.Sent.Where(mail => mail.To.Contains(Address(person))).Select(mail => mail.Text),
        ]);

    public override Task<int> Reminders() => Task.FromResult(mailbox.Sent.Count(IsReminder));

    private bool IsReminder(FakeMail mail) =>
        mail.To.Contains(mailbox.Address) && mail.Header(EmailMime.Reference) != null;
}
