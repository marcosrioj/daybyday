using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Sms.Business.Message.Abstractions;
using DayByDay.Sms.Business.Message.Simulation;
using DayByDay.Sms.Common.Persistence.Entities;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Sms;

// An account holder and what they do, in the words of a test.
internal sealed class SmsOwner(SmsHarness app, Guid id)
{
    // What the messages that only add somebody to the list are about.
    private string? first;

    public Guid Id => id;

    public Task<T> Do<T>(Func<ISmsService, Task<T>> act, string? agent = null) => app.As(id, act, agent);

    public Task<SmsStatusDto> Status() => Do(service => service.Status(default));

    // ---- their phone ----

    public async Task<Guid> Ask(string number) =>
        await Do(service => service.StartVerification(new(number, true, SmsNotice.Version), default));

    public Task<bool> Prove(Guid verification, string code = SimulatedSms.Code) =>
        Do(service => service.CheckVerification(verification, new(code, SmsHarness.Zone), default));

    // Verifies a phone and agrees to everything, as the page does in two steps.
    public async Task Connect(string number, string code = SimulatedSms.Code)
    {
        Assert.True(await Prove(await Ask(number), code));
        await Choose(settings => settings);
    }

    // Every choice is on unless the test changes it. The responsibility and OpenAI stay as they are.
    public async Task Choose(Func<SmsSettingsRequestDto, SmsSettingsRequestDto> change)
    {
        var phone = (await Status()).Phone!;
        await Do(service =>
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
                        phone.Reading,
                        phone.Sorting,
                        phone.ResponsibleSinceUtc != null,
                        false,
                        SmsNotice.Version
                    )
                ),
                default
            )
        );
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
                    SmsHarness.Zone,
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
                        SmsHarness.Zone,
                        StartUtc: item.StartUtc,
                        EndUtc: item.EndUtc
                    )
                ),
                default
            )
        );
    }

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

    public Task Remind(string kind, string itemId, int? lead = null, bool on = true) =>
        Do(service => service.SetReminder(kind, itemId, new(on, lead), default));

    // Lets OpenAI read replies in a person's own words.
    public Task Reads(bool on = true) => Choose(settings => settings with { Reading = on });

    // Lets OpenAI also add tasks and events from texts and link the conversations to those that exist.
    public Task Sorts() => Choose(settings => settings with { Reading = true, Sorting = true });

    // Takes the responsibility for texting people who agreed to nothing.
    public Task Answers() => Choose(settings => settings with { Responsibility = true });

    // ---- the people they text ----

    // Somebody joins the list with a message to them. This one goes again, because the tests write their own.
    public async Task<Guid> Guest(string? name, string number, string? language = null)
    {
        first ??= await Event("First contact", app.Clock.Now.AddDays(1));
        var draft = await Do(service =>
            service.CreateDraft(
                new(ConversationEntry.Event, first, "", Number: number, Name: name, Language: language),
                default
            )
        );
        await Do(service => service.DeleteDraft(draft.Id, default));
        return draft.ParticipantId;
    }

    // Somebody whose number the user found, such as in a job posting. A name is not needed.
    public Task<Guid> Stranger(string number, string? language = null) => Guest(null, number, language);

    public async Task<SmsParticipantDto> Person(Guid guest) =>
        (await Status()).Participants.Single(item => item.Id == guest);

    public Task<Guid> Agreed(Guid guest, bool granted = true, DateTimeOffset? at = null) =>
        Do(service =>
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

    // Writes, looks at the preview and approves it.
    public async Task<SmsSendResultDto> Invite(
        string eventId,
        Guid guest,
        string text = "",
        bool title = false
    )
    {
        var draft = await Do(service =>
            service.CreateDraft(
                new(ConversationEntry.Event, eventId, text, guest, IncludeTitle: title),
                default
            )
        );
        return await Do(service => service.SendDraft(draft.Id, new(draft.Preview.Approval), default));
    }

    // Approves an answer in a conversation after reading its preview.
    public async Task<SmsSendResultDto> Answer(Guid thread, string text)
    {
        var preview = await Do(service => service.Preview(new(ThreadId: thread, Text: text), default));
        return await Do(service => service.Reply(thread, new(text, preview.Approval), default));
    }

    // A text message to the service number in simulation, from their own phone or from a participant's.
    public Task Says(string text, Guid? guest = null) =>
        Do(service => service.Simulate(new(text, guest), default));

    // A text message to the service number in simulation from somebody whom they never texted.
    public Task Hears(string from, string text) =>
        Do(service => service.Simulate(new(text, Number: from), default));

    public Task<SmsThreadDto> Thread(Guid thread) => Do(service => service.Thread(thread, default));

    public Task<SmsThreadPageDto> Threads(SmsThreadQueryDto? query = null) =>
        Do(service => service.Threads(query ?? new(), default));

    // Links a conversation to one more task or event, or takes the link away.
    public Task<bool> Link(Guid thread, string kind, string itemId, bool linked = true) =>
        Do(service => service.LinkThread(thread, kind, itemId, new(linked), default));

    public async Task<SmsMessageDto[]> Reviews() =>
        (await Do(service => service.Reviews(0, 50, default))).Items;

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

    public Task<SmsHarness.Letter[]> Letters() => app.Letters(id);

    // The last message to this phone.
    public async Task<SmsHarness.Letter> Last(string number) =>
        (await Letters()).Last(item => item.To == number);

    // Who did what, newest first, as "action outcome".
    public async Task<string[]> Actions() => [.. (await app.Activity(id)).Items.Select(item => item.Action)];
}
