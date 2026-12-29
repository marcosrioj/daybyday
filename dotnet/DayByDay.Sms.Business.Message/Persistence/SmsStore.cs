using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Persistence;

// What the handlers of one user share: the rows of that user, their key, their phone, their number and who agreed to what.
internal sealed class SmsStore(
    IDbContextFactory<SmsDbContext> factory,
    ICurrentUser user,
    IUserKeys keys,
    ILookupDigest digest,
    SmsPolicy policy
)
{
    // The number of a user together with the generation that they have it for.
    public sealed record Route(AssignmentEntry Assignment, LineEntry Line);

    public Guid UserId => user.UserId;

    // The channel of what the user does now, for the rows that keep it.
    public string Source => user.Source ?? (user.Agent == null ? "web" : "mcp");

    public async Task<SmsDbContext> Open(CancellationToken ct)
    {
        var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = user.UserId;
        return db;
    }

    // Phones and texts are never kept without the key of their user.
    public async Task<UserKey> Key(CancellationToken ct) =>
        await keys.Get(user.UserId, ct) ?? throw new ApiErrorException("sms_key_required", 409);

    // Null when the user has no key yet. Then no text message of theirs exists.
    public Task<UserKey?> FindKey(CancellationToken ct) => keys.Get(user.UserId, ct);

    public string Digest(string number) => SmsDigests.Phone(digest, number);

    // Who a limit of this user counts.
    public string Subject => SmsDigests.Subject(digest, user.UserId.ToString("N"));

    // The phone that counts in the present mode. One that was verified in simulation has no value in live mode.
    public Task<PhoneEntry?> Phone(SmsDbContext db, CancellationToken ct)
    {
        var provider = policy.Provider;
        return db.Phones.SingleOrDefaultAsync(row => row.RevokedUtc == null && row.Provider == provider, ct);
    }

    public async Task<Route?> Current(SmsDbContext db, CancellationToken ct)
    {
        var provider = policy.Provider;
        var row = await db
            .Assignments.Where(row => row.EndedUtc == null)
            .Join(db.Lines, row => row.LineId, line => line.Id, (row, line) => new { row, line })
            .Where(pair => pair.line.Provider == provider)
            .SingleOrDefaultAsync(ct);
        return row == null ? null : new(row.row, row.line);
    }

    // Whether the person of this phone agreed to this purpose from this number, and did not opt out afterwards.
    public async Task<bool> Consented(
        SmsDbContext db,
        LineEntry line,
        string recipient,
        string purpose,
        CancellationToken ct
    ) =>
        ConsentRules.Covers(
            await Latest(db, line, recipient, purpose, ct),
            await LastOptOut(db, line, recipient, ct)
        );

    // What allows a message to another person from this number.
    public async Task<Permission> Permission(
        SmsDbContext db,
        LineEntry line,
        string recipient,
        CancellationToken ct
    ) =>
        ConsentRules.Decide(
            await Latest(db, line, recipient, SmsPurposes.Appointments, ct),
            await db
                .Consents.AsNoTracking()
                .Where(row =>
                    row.Recipient == recipient
                    && row.Purpose == SmsPurposes.Appointments
                    && row.Method != ConsentEntry.Web
                )
                .OrderByDescending(row => row.RecordedUtc)
                .ThenByDescending(row => row.Id)
                .FirstOrDefaultAsync(ct),
            await LastOptOut(db, line, recipient, ct),
            await ResponsibleSince(db, line, ct) != null
        );

    // When the user took the responsibility for texting people who did not agree, or null. It is taken once for a service
    // number, because that number and its account are at risk, and holds whichever phone the user has.
    public async Task<DateTimeOffset?> ResponsibleSince(SmsDbContext db, LineEntry line, CancellationToken ct)
    {
        var latest = await db
            .Consents.AsNoTracking()
            .Where(row =>
                row.Purpose == SmsPurposes.Responsibility
                && row.LineId == line.Id
                && row.Generation == line.Generation
            )
            .OrderByDescending(row => row.RecordedUtc)
            .ThenByDescending(row => row.Id)
            .FirstOrDefaultAsync(ct);
        return latest is { Granted: true } ? latest.RecordedUtc : null;
    }

    public Task<ConsentEntry?> Latest(
        SmsDbContext db,
        LineEntry line,
        string recipient,
        string purpose,
        CancellationToken ct
    ) =>
        db
            .Consents.AsNoTracking()
            .Where(row =>
                row.Recipient == recipient
                && row.Purpose == purpose
                && row.LineId == line.Id
                && row.Generation == line.Generation
            )
            .OrderByDescending(row => row.RecordedUtc)
            .ThenByDescending(row => row.Id)
            .FirstOrDefaultAsync(ct);

    // An opt-out counts for every number of the same messaging service.
    public Task<bool> Suppressed(SmsDbContext db, LineEntry line, string recipient, CancellationToken ct) =>
        db.Suppressions.AnyAsync(
            row =>
                row.Provider == line.Provider
                && row.ServiceSid == line.ServiceSid
                && row.Recipient == recipient
                && row.LiftedUtc == null,
            ct
        );

    public Task<DateTimeOffset?> LastOptOut(
        SmsDbContext db,
        LineEntry line,
        string recipient,
        CancellationToken ct
    ) =>
        db
            .Suppressions.Where(row =>
                row.Provider == line.Provider
                && row.ServiceSid == line.ServiceSid
                && row.Recipient == recipient
            )
            .OrderByDescending(row => row.CreatedUtc)
            .Select(row => (DateTimeOffset?)row.CreatedUtc)
            .FirstOrDefaultAsync(ct);

    // How many messages went to this phone, or wait to go, since the person last wrote. A request for help is no answer.
    public async Task<int> Unanswered(SmsDbContext db, string recipient, CancellationToken ct)
    {
        var answered = await db
            .Messages.Where(row =>
                row.Direction == MessageEntry.In
                && row.Kind != MessageEntry.Help
                && db.Participants.Any(person => person.Id == row.ParticipantId && person.Digest == recipient)
            )
            .MaxAsync(row => (DateTimeOffset?)row.CreatedUtc, ct);
        return await db
            .Dispatches.Where(row =>
                row.Destination == recipient
                && row.Use != SmsPolicy.Control
                && (answered == null || row.CreatedUtc > answered)
            )
            .Join(
                db.Messages.Where(row =>
                    row.State == SmsStates.Pending
                    || row.State == SmsStates.Accepted
                    || row.State == SmsStates.Sent
                    || row.State == SmsStates.Delivered
                    || row.State == SmsStates.Unknown
                ),
                row => row.Id,
                message => message.Id,
                (row, message) => row.Id
            )
            .CountAsync(ct);
    }

    // Whether this generation of the number already wrote to the phone. The first message says how to opt out.
    public Task<bool> Introduced(SmsDbContext db, LineEntry line, string recipient, CancellationToken ct) =>
        db.Contacts.AnyAsync(
            row => row.LineId == line.Id && row.Generation == line.Generation && row.Recipient == recipient,
            ct
        );
}
