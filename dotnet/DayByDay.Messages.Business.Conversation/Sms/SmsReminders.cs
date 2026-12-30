using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Reminders;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Business.Session.Users.Abstractions;

namespace DayByDay.Messages.Business.Conversation.Sms;

// Reminders by text message, to the phone that the user verified and only with their consent.
internal sealed class SmsReminders(
    SmsStore store,
    SmsPolicy policy,
    MessageThreads threads,
    MessageOrders orders,
    SmsOutbox outbox,
    SmsNotices notices,
    IUserDirectory users,
    TimeProvider clock
) : IReminderChannel
{
    public string Id => MessageChannels.Sms;

    public async Task<(ReminderWay? Way, string? Problem)> Find(
        MessagesDbContext db,
        Guid? mailbox,
        CancellationToken ct
    )
    {
        if (await store.Phone(db, ct) is not { } phone)
        {
            return (null, "no_phone");
        }
        if (await store.Current(db, ct) is not { } route)
        {
            return (null, "no_number");
        }
        // Consent that was given again starts anew, so nothing from before it is sent.
        var consent = await store.Latest(db, route.Line, phone.Digest, SmsPurposes.Reminders, ct);
        return (
            new SmsReminderWay(phone, route, consent is { Granted: true } ? consent.RecordedUtc : null),
            null
        );
    }

    public async Task<string?> Missing(MessagesDbContext db, CancellationToken ct)
    {
        if (policy.Provider == null)
        {
            return "disabled";
        }
        if (await store.Current(db, ct) is not { } route)
        {
            return "no_number";
        }
        return await store.Phone(db, ct) is not { } phone ? "no_phone"
            : await store.Suppressed(db, route.Line, phone.Digest, ct) ? "opted_out"
            : !phone.Reminders ? "reminders_off"
            : null;
    }

    public async Task<ReminderWay> Require(MessagesDbContext db, Guid? mailbox, CancellationToken ct)
    {
        var phone = await store.Phone(db, ct) ?? throw new ApiErrorException("sms_phone_required", 409);
        if (!phone.Reminders)
        {
            throw new ApiErrorException("sms_reminders_off", 409);
        }
        return (await Find(db, mailbox, ct)).Way ?? throw new ApiErrorException("sms_number_required", 409);
    }

    public async Task<string?> Problem(MessagesDbContext db, ReminderWay way, CancellationToken ct)
    {
        var (phone, route, _) = (SmsReminderWay)way;
        return policy.Stopped ? "stopped"
            : !policy.RemindersOn || !policy.Covers(SmsPolicy.Reminders) ? "not_enabled"
            : await users.Find(store.UserId, ct) == null ? "account_disabled"
            : phone.PausedUtc != null ? "paused"
            : await store.Suppressed(db, route.Line, phone.Digest, ct) ? "opted_out"
            : !phone.Reminders
            || !await store.Consented(db, route.Line, phone.Digest, SmsPurposes.Reminders, ct)
                ? "reminders_off"
            : null;
    }

    public async Task<MessageEntry> Write(
        MessagesDbContext db,
        ReminderWay way,
        PlannerItem item,
        ReminderRules.Plan plan,
        string order,
        CancellationToken ct
    )
    {
        var (phone, route, _) = (SmsReminderWay)way;
        var key = await store.Key(ct);
        var thread = await threads.Open(db, key, route, item, null, ct);
        // An earlier reminder of the same item that still waits would come together with this one.
        await orders.Cancel(
            db,
            new(Conversation: thread.Id, Kind: MessageEntry.Reminder),
            MessageStates.Cancelled,
            "replaced",
            ct
        );
        var commands = policy.ActionsOn && await notices.Commands(db, route, phone, ct);
        var title = await notices.Titles(db, route, phone, ct);
        var message = outbox.Add(
            db,
            key,
            route,
            thread,
            new(
                order,
                MessageEntry.Reminder,
                MessageEntry.Owner,
                key.OpenPhone(phone.Id, phone.Number),
                SmsPurposes.Reminders,
                SmsPolicy.Reminders,
                clock.GetUtcNow(),
                plan.ExpiresUtc!.Value
            ),
            WordingRules.Reminder(
                item,
                way.Usual.Zone,
                title,
                item.Simple,
                commands,
                !await store.Introduced(db, route.Line, phone.Digest, ct)
            )
        );
        message.IncludeTitle = title;
        return message;
    }
}
