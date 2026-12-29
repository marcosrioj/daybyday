using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Sms.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.ConfigureSmsPhone;

// Saves how and when the phone gets messages. Each of the four choices is a consent of its own, with a record when it is
// given and when it ends. A choice that ends cancels what it had allowed, and what still waits is written again. Whether
// OpenAI reads replies, and whether it adds and links tasks and events, are plain settings, because they allow no message.
// It also saves what messages to other people need: the user's first and last name and, for people who did not agree, the
// responsibility of the user, which is a record of its own.
internal sealed class ConfigureSmsPhoneCommandHandler(
    SmsStore store,
    SmsPolicy policy,
    SmsRoutes routes,
    SmsRewording rewording,
    SmsOutbox outbox,
    SmsConsents consents,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<ConfigureSmsPhoneCommand, bool>
{
    public async Task<bool> Handle(ConfigureSmsPhoneCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var zone = LocalTime.Find(request.Zone)
            ?? throw Rejected("zone", "Use an IANA time zone such as America/Toronto.");
        var quietFrom = Minute(request.QuietFrom, "quietFrom");
        var quietTo = Minute(request.QuietTo, "quietTo");
        var dayMinute = Minute(request.DayTime, "dayTime");
        if (request.LeadMinutes is < 0 or > SmsLimits.MaxLead)
        {
            throw Rejected("leadMinutes", $"Use 0 to {SmsLimits.MaxLead} minutes.");
        }
        // Whoever writes notes to the number needs their answers read as well. Otherwise a note could go to a person who waits.
        if (request is { Sorting: true, Reading: false })
        {
            throw Rejected("sorting", "OpenAI has to read your replies too.");
        }
        var sender = SenderRules.Read(request.SenderName);

        var now = clock.GetUtcNow();
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var phone = await store.Phone(db, ct) ?? throw new ApiErrorException("sms_phone_required", 409);
        if (phone.Version != request.Version)
        {
            throw ApiErrorException.Conflict;
        }
        var route = await store.Current(db, ct) ?? throw new ApiErrorException("sms_number_required", 409);
        var responsible = await store.ResponsibleSince(db, route.Line, ct) != null;
        var before = Describe(phone, key.OpenSender(phone.Id, phone.SenderName), responsible);
        (string Purpose, bool Was, bool Now)[] choices =
        [
            (SmsPurposes.Reminders, phone.Reminders, request.Reminders),
            (SmsPurposes.Commands, phone.Commands, request.Commands),
            (SmsPurposes.Forwarding, phone.Forwarding, request.Forwarding),
            (SmsPurposes.Previews, phone.Previews, request.Previews),
        ];
        if (choices.Any(choice => choice is { Was: false, Now: true }))
        {
            SmsConsents.CheckNotice(request.NoticeVersion);
            // Whoever opted out by text message opts in by text message first. Then they choose here again.
            if (await store.Suppressed(db, route.Line, phone.Digest, ct))
            {
                throw new ApiErrorException("sms_opted_out", 409);
            }
        }
        if (request.Responsibility && !responsible)
        {
            SmsConsents.CheckNotice(request.NoticeVersion);
            if (!policy.ResponsibilityOn)
            {
                throw new ApiErrorException("sms_responsibility_off", 409);
            }
        }
        foreach (
            var (purpose, was, chosen) in choices.Append(
                (SmsPurposes.Responsibility, responsible, request.Responsibility)
            )
        )
        {
            if (was != chosen)
            {
                consents.Choose(db, route.Line, phone.Digest, purpose, chosen);
            }
        }
        phone.Zone = zone.Id;
        phone.QuietFrom = quietFrom;
        phone.QuietTo = quietTo;
        phone.DayMinute = dayMinute;
        phone.LeadMinutes = request.LeadMinutes;
        phone.SenderName = key.SealSender(phone.Id, sender);
        phone.Reminders = request.Reminders;
        phone.Commands = request.Commands;
        phone.Forwarding = request.Forwarding;
        phone.Previews = request.Previews;
        phone.Reading = request.Reading;
        phone.Sorting = request.Sorting;
        phone.PausedUtc = request.Paused ? phone.PausedUtc ?? now : null;
        phone.Version++;
        phone.UpdatedUtc = now;
        await db.SaveChangesAsync(ct);
        await Withdraw(db, choices, phone.Digest, ct);
        await Reword(db, key, route, phone, ct);
        // The plan of every reminder depends on these settings.
        await db
            .Reminders.Where(row => row.State == ReminderEntry.Active)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.CheckUtc, now), ct);
        await transaction.CommitAsync(ct);

        var after = Describe(phone, sender, request.Responsibility);
        await history.Record(
            "sms_settings_update",
            SmsHistory.Settings,
            [.. before.Keys.Select(field => new FieldChange(field, before[field], after[field]))]
        );
        return true;
    }

    private async Task Withdraw(
        SmsDbContext db,
        (string Purpose, bool Was, bool Now)[] choices,
        string recipient,
        CancellationToken ct
    )
    {
        foreach (var (purpose, was, chosen) in choices)
        {
            if (!was || chosen)
            {
                continue;
            }
            var scope = new SmsRoutes.Scope(Recipient: recipient);
            switch (purpose)
            {
                case SmsPurposes.Reminders:
                    await routes.Cancel(
                        db,
                        scope with
                        {
                            Kind = MessageEntry.Reminder,
                        },
                        SmsStates.Cancelled,
                        "reminders_off",
                        ct
                    );
                    break;
                case SmsPurposes.Forwarding:
                    await routes.Cancel(
                        db,
                        scope with
                        {
                            Kind = MessageEntry.Notification,
                        },
                        SmsStates.Cancelled,
                        "forwarding_off",
                        ct
                    );
                    break;
            }
        }
    }

    // What still waits for this phone holds only what the person wants on it now. A worker that read the earlier words loses
    // its claim, and what a worker already offered to the provider stays as it is.
    private async Task Reword(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route route,
        PhoneEntry phone,
        CancellationToken ct
    )
    {
        foreach (var words in await rewording.Find(db, key, route, phone, ct))
        {
            var message = words.Message;
            if (
                await db
                    .Dispatches.Where(row =>
                        row.Id == message.Id
                        && (row.State == DispatchEntry.Queued || row.State == DispatchEntry.Claimed)
                    )
                    .ExecuteUpdateAsync(
                        set =>
                            set.SetProperty(row => row.State, DispatchEntry.Queued)
                                .SetProperty(row => row.ClaimId, (Guid?)null),
                        ct
                    ) == 1
            )
            {
                outbox.Write(message, key, words.Text);
                message.IncludeTitle = words.IncludeTitle;
                message.Version++;
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private static Dictionary<string, string?> Describe(PhoneEntry phone, string sender, bool responsible) =>
        new()
        {
            ["Time zone"] = phone.Zone,
            ["Quiet hours"] = $"{ClockRules.Write(phone.QuietFrom)} to {ClockRules.Write(phone.QuietTo)}",
            ["Lead time"] = $"{phone.LeadMinutes} minutes",
            ["Time for a date"] = ClockRules.Write(phone.DayMinute),
            ["Your first and last name"] = sender,
            ["Reminders"] = OnOff(phone.Reminders),
            ["Replies that do something"] = OnOff(phone.Commands),
            ["Forwarded answers"] = OnOff(phone.Forwarding),
            ["Titles and names"] = OnOff(phone.Previews),
            ["OpenAI reads the replies"] = OnOff(phone.Reading),
            ["OpenAI adds tasks and events"] = OnOff(phone.Sorting),
            ["Responsibility for people who did not agree"] = OnOff(responsible),
            ["Paused"] = OnOff(phone.PausedUtc != null),
        };

    private static string OnOff(bool value) => value ? "On" : "Off";

    private static int Minute(string? time, string field) =>
        ClockRules.Read(time) ?? throw Rejected(field, "Use a time such as 09:00.");

    private static ApiErrorException Rejected(string field, string reason) =>
        ApiErrorException.Rejected("invalid_sms", field, reason);
}
