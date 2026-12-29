using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Projections;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Business.Message.Simulation;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsStatus;

internal sealed class GetSmsStatusQueryHandler(
    SmsStore store,
    SmsPolicy policy,
    ISmsSetup setup,
    SmsViews views,
    TimeProvider clock
) : IRequestHandler<GetSmsStatusQuery, SmsStatusDto>
{
    public async Task<SmsStatusDto> Handle(GetSmsStatusQuery query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        var key = await store.FindKey(ct);
        var route = await store.Current(db, ct);
        var held = await db.Installations.AnyAsync(row => row.HeldUtc != null, ct);
        var phone = key == null ? null : await store.Phone(db, ct);
        var earlier =
            key == null || phone != null
                ? null
                : await db.Phones.AsNoTracking().SingleOrDefaultAsync(row => row.RevokedUtc == null, ct);
        var suppressed =
            phone != null && route != null && await store.Suppressed(db, route.Line, phone.Digest, ct);
        var responsibleSince =
            phone == null || route == null ? null : await store.ResponsibleSince(db, route.Line, ct);
        var loose = await db.Messages.CountAsync(row => row.ConversationId == null && row.NeedsReview, ct);
        return new(
            policy.Mode,
            policy.Stopped || held,
            Problem(key, route, held),
            SmsNotice.Version,
            new(
                policy.RemindersOn && policy.Covers(SmsPolicy.Reminders),
                policy.ActionsOn,
                policy.ParticipantsOn && policy.Covers(SmsPolicy.Appointments),
                policy.RepliesOn && policy.Covers(SmsPolicy.Replies),
                policy.ResponsibilityOn
            ),
            route == null
                ? null
                : new(route.Line.Phone, route.Line.Label, route.Assignment.SuspendedUtc != null),
            key == null || phone == null ? null : SmsViews.Phone(key, phone, responsibleSince, suppressed),
            key == null || earlier == null
                ? null
                : PhoneRules.Mask(key.OpenPhone(earlier.Id, earlier.Number)),
            key == null ? null : await Verification(db, key, now, ct),
            key == null ? [] : await views.Participants(db, key, route, ct),
            policy.Prices.Currency,
            await SmsLedger.Count(db, SmsLedger.PerUser, store.Subject, SmsLedger.Day, now, ct),
            policy.UserDaily,
            await db.Conversations.SumAsync(row => row.Unread, ct),
            await db.Conversations.CountAsync(row => row.NeedsReview, ct) + loose,
            await db.Conversations.CountAsync(row => row.NeedsReview || row.Unread > 0, ct) + loose,
            (int)policy.Keep.TotalDays
        );
    }

    // The first thing that is missing before the user can connect a phone.
    private string? Problem(UserKey? key, SmsStore.Route? route, bool held) =>
        policy.Provider == null ? "disabled"
        : key == null ? "no_key"
        : policy.Stopped || held ? "stopped"
        : route == null ? "no_number"
        : route.Assignment.SuspendedUtc != null || route.Line.Status != LineEntry.Active ? "number_not_ready"
        : policy.Live && (!setup.HasCredentials || policy.VerifyService == null) ? "no_verification"
        : null;

    private async Task<SmsVerificationDto?> Verification(
        SmsDbContext db,
        UserKey key,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var provider = policy.Provider;
        var row = await db
            .Verifications.AsNoTracking()
            .SingleOrDefaultAsync(
                row =>
                    row.State == VerificationEntry.Pending
                    && row.Provider == provider
                    && row.ExpiresUtc > now,
                ct
            );
        return row == null
            ? null
            : new(
                row.Id,
                PhoneRules.Mask(key.OpenVerification(row.Id, row.Number)),
                row.ExpiresUtc,
                row.SentUtc + VerificationRules.ResendAfter,
                Math.Max(0, VerificationRules.MaxChecks - row.Checks),
                policy.Simulated ? SimulatedSms.Code : null
            );
    }
}
