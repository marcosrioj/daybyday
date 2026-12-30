using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Persistence;

// What text messages need besides: the phone of the user, their number and who agreed to what.
internal sealed class SmsStore(
    IDbContextFactory<MessagesDbContext> factory,
    ICurrentUser user,
    IUserKeys keys,
    ILookupDigest digest,
    SmsPolicy policy
) : MessageStore(factory, user, keys, digest)
{
    private readonly ILookupDigest digest = digest;

    // The number of a user together with the generation that they have it for.
    public sealed record Route(AssignmentEntry Assignment, LineEntry Line);

    public string Digest(string number) => MessageDigests.Phone(digest, number);

    // The phone that counts in the present mode. One that was verified in simulation has no value in live mode.
    public Task<PhoneEntry?> Phone(MessagesDbContext db, CancellationToken ct)
    {
        var provider = policy.Provider;
        return db.Phones.SingleOrDefaultAsync(row => row.RevokedUtc == null && row.Provider == provider, ct);
    }

    public async Task<Route?> Current(MessagesDbContext db, CancellationToken ct)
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
        MessagesDbContext db,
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
        MessagesDbContext db,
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
    public async Task<DateTimeOffset?> ResponsibleSince(
        MessagesDbContext db,
        LineEntry line,
        CancellationToken ct
    )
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
        MessagesDbContext db,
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
    public Task<bool> Suppressed(
        MessagesDbContext db,
        LineEntry line,
        string recipient,
        CancellationToken ct
    ) =>
        db.Suppressions.AnyAsync(
            row =>
                row.Provider == line.Provider
                && row.ServiceSid == line.ServiceSid
                && row.Recipient == recipient
                && row.LiftedUtc == null,
            ct
        );

    public Task<DateTimeOffset?> LastOptOut(
        MessagesDbContext db,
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
    public async Task<int> Unanswered(MessagesDbContext db, string recipient, CancellationToken ct)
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
                    row.State == MessageStates.Pending
                    || row.State == MessageStates.Accepted
                    || row.State == MessageStates.Sent
                    || row.State == MessageStates.Delivered
                    || row.State == MessageStates.Unknown
                ),
                row => row.Id,
                message => message.Id,
                (row, message) => row.Id
            )
            .CountAsync(ct);
    }

    // Whether this generation of the number already wrote to the phone. The first message says how to opt out.
    public Task<bool> Introduced(
        MessagesDbContext db,
        LineEntry line,
        string recipient,
        CancellationToken ct
    ) =>
        db.Contacts.AnyAsync(
            row => row.LineId == line.Id && row.Generation == line.Generation && row.Recipient == recipient,
            ct
        );
}
