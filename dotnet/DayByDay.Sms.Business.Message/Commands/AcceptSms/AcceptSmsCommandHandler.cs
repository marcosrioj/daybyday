using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.AcceptSms;

// Saves the message before the provider is told that it arrived. An opt-out counts from this moment, for every number of
// the messaging service and in every mode. Everything else waits for the worker, which does it as the user.
// The user comes from the number and its assignment, never from the message. A message that does not certainly belong to the
// present user of the number keeps no text and no user.
internal sealed class AcceptSmsCommandHandler(
    IDbContextFactory<SmsDbContext> factory,
    SmsLedger ledger,
    SmsPolicy policy,
    IFileVault vault,
    ILookupDigest digest,
    TimeProvider clock
) : IRequestHandler<AcceptSmsCommand, bool>
{
    // The text of a phone that writes more in one day is not kept. Its opt-out still counts.
    private const int SenderPerDay = 200;

    public async Task<bool> Handle(AcceptSmsCommand command, CancellationToken ct)
    {
        var message = command.Message;
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var service = await db
            .Lines.Where(row => row.Provider == message.Provider && row.Phone == message.To)
            .Select(row => row.ServiceSid)
            .SingleOrDefaultAsync(ct);
        if (service == null || (message.ServiceId != null && message.ServiceId != service))
        {
            throw ApiErrorException.Denied;
        }
        var number = PhoneRules.Normalize(message.From) ?? message.From;
        var sender = SmsDigests.Phone(digest, number);
        var allowed = await ledger.Take("inbound", sender, TimeSpan.FromDays(1), SenderPerDay, now, ct);

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockService(service, ct);
            var known = await db
                .Receipts.IgnoreQueryFilters()
                .AnyAsync(
                    row =>
                        row.Provider == message.Provider
                        && row.Account == message.Account
                        && row.MessageSid == message.MessageId,
                    ct
                );
            if (known)
            {
                return true;
            }
            var line = await db.Lines.AsNoTracking().SingleAsync(row => row.Phone == message.To, ct);
            var assignment = await db
                .Assignments.IgnoreQueryFilters()
                .AsNoTracking()
                .SingleOrDefaultAsync(row => row.LineId == line.Id && row.EndedUtc == null, ct);
            var owner =
                assignment != null && await IsOwner(db, assignment.UserId, message.Provider, sender, ct);
            var (control, clear) = Control(message);
            // The owner can write "do not text me, call me" to a person who waits for their answer.
            if (clear && owner && await IsAsked(db, assignment!.UserId, ct))
            {
                (control, clear) = (null, false);
            }
            await Suppress(db, line, sender, control, clear, now, ct);

            var problem =
                await db.Lines.AnyAsync(row => row.Phone == number, ct) ? "loop"
                : assignment == null ? "unassigned"
                : !owner && !await IsParticipant(db, assignment.UserId, sender, ct) ? "unknown_sender"
                : control != null ? null
                : policy.Provider != message.Provider ? "disabled"
                : !allowed ? "too_many"
                : null;
            // The person may still answer the earlier user of this number. Nobody reads the text until the present user
            // wrote to them too, which is long after that, because a number waits before somebody else gets it.
            var certain =
                problem == null
                && (
                    !await Wrote(db, assignment!, sender, before: true, ct)
                    || await Wrote(db, assignment!, sender, before: false, ct)
                );
            if (!certain && control == null)
            {
                problem ??= "earlier_user";
            }
            var id = Guid.NewGuid();
            db.Receipts.Add(
                new()
                {
                    Id = id,
                    UserId = problem == null ? assignment!.UserId : null,
                    AssignmentId = problem == null ? assignment!.Id : null,
                    Provider = message.Provider,
                    Account = message.Account,
                    MessageSid = message.MessageId,
                    LineId = line.Id,
                    Sender = sender,
                    Control = control,
                    Payload =
                        problem == null
                            ? new SmsPayload(
                                certain ? message.Text : "",
                                message.Files,
                                message.Control != null || ControlRules.AnsweredByProvider(message.Text)
                            ).Seal(vault, id)
                            : null,
                    Segments = message.Segments,
                    State = problem == null ? ReceiptEntry.Waiting : ReceiptEntry.Dropped,
                    Outcome = problem,
                    NextAttemptUtc = problem == null ? now : null,
                    CreatedUtc = now,
                    FinishedUtc = problem == null ? null : now,
                }
            );
            await db.SaveChangesAsync(ct);
            await db
                .Lines.Where(row => row.Id == line.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastInboundUtc, now), ct);
            await transaction.CommitAsync(ct);
        }
        var prices = policy.Prices;
        await ledger.Estimate(
            DateOnly.FromDateTime(now.UtcDateTime),
            message.Provider,
            UsageEntry.Inbound,
            prices.Currency,
            message.Segments,
            message.Segments * prices.Inbound,
            ct
        );
        return true;
    }

    // The provider's word comes first. Clear says that it was asked in other words than one of the known ones.
    private static (string? Control, bool Clear) Control(InboundSms message) =>
        message.Control != null ? (message.Control, false) : ControlRules.Read(message.Text);

    // Whether another person wrote to the user and waits for an answer.
    private static Task<bool> IsAsked(SmsDbContext db, Guid user, CancellationToken ct) =>
        db
            .Conversations.IgnoreQueryFilters()
            .AnyAsync(
                row =>
                    row.UserId == user
                    && row.Kind == ConversationEntry.Guest
                    && row.State == ConversationEntry.Open
                    && row.NeedsReview,
                ct
            );

    private static async Task Suppress(
        SmsDbContext db,
        LineEntry line,
        string sender,
        string? control,
        bool clear,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var active = db.Suppressions.Where(row =>
            row.Provider == line.Provider
            && row.ServiceSid == line.ServiceSid
            && row.Recipient == sender
            && row.LiftedUtc == null
        );
        if (control == ControlRules.Stop && !await active.AnyAsync(ct))
        {
            db.Suppressions.Add(
                new()
                {
                    Id = Guid.NewGuid(),
                    Provider = line.Provider,
                    ServiceSid = line.ServiceSid,
                    Recipient = sender,
                    Reason = clear ? SuppressionEntry.Withdrawal : SuppressionEntry.Stop,
                    CreatedUtc = now,
                }
            );
        }
        else if (control == ControlRules.Start)
        {
            await active.ExecuteUpdateAsync(set => set.SetProperty(row => row.LiftedUtc, now), ct);
        }
    }

    private static Task<bool> IsOwner(
        SmsDbContext db,
        Guid user,
        string provider,
        string sender,
        CancellationToken ct
    ) =>
        db
            .Phones.IgnoreQueryFilters()
            .AnyAsync(
                row =>
                    row.UserId == user
                    && row.Provider == provider
                    && row.Digest == sender
                    && row.RevokedUtc == null,
                ct
            );

    private static Task<bool> IsParticipant(
        SmsDbContext db,
        Guid user,
        string sender,
        CancellationToken ct
    ) =>
        db
            .Participants.IgnoreQueryFilters()
            .AnyAsync(row => row.UserId == user && row.Digest == sender && row.RemovedUtc == null, ct);

    // Whether the number wrote to this phone for its present user, or for one before them.
    private static Task<bool> Wrote(
        SmsDbContext db,
        AssignmentEntry assignment,
        string sender,
        bool before,
        CancellationToken ct
    ) =>
        db.Contacts.AnyAsync(
            row =>
                row.LineId == assignment.LineId
                && row.Recipient == sender
                && (
                    before ? row.Generation < assignment.Generation : row.Generation == assignment.Generation
                ),
            ct
        );
}
