using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Business.Conversation.Sms.Receive;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.AcceptSms;

// Saves the message before the provider is told that it arrived. An opt-out counts from this moment, for every number of
// the messaging service and in every mode. Everything else waits for the worker, which does it as the user.
// The user comes from the number and its assignment, never from the message. Anybody can write to them. A message that does
// not certainly belong to the present user of the number, or that comes from somebody they blocked, keeps no text and no
// user.
internal sealed class AcceptSmsCommandHandler(
    IDbContextFactory<MessagesDbContext> factory,
    SmsLedger ledger,
    SmsPolicy policy,
    IFileVault vault,
    ILookupDigest digest,
    TimeProvider clock
) : IRequestHandler<AcceptSmsCommand, bool>
{
    // The text of a phone that writes more in one day is not kept. Its opt-out still counts.
    private const int SenderPerDay = 200;

    // How many senders that a user never had to do with can reach them in one day.
    private const int StrangersPerDay = 100;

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
        var sender = MessageDigests.Phone(digest, number);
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
                        && row.ExternalId == message.MessageId,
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
            var person = assignment == null || owner ? null : await Person(db, assignment.UserId, sender, ct);
            var stranger = assignment != null && !owner && person == null;
            var (control, clear) = Control(message);
            // The owner can write "do not text me, call me" to a person who waits for their answer. And nobody asks for the
            // end of messages that they never got: a company writes "no more texts: reply STOP" to everybody.
            if (
                clear
                && (
                    owner && await IsAsked(db, assignment!.UserId, ct)
                    || stranger && !await db.Contacts.AnyAsync(row => row.Recipient == sender, ct)
                )
            )
            {
                (control, clear) = (null, false);
            }
            await Suppress(db, line, sender, control, clear, now, ct);

            var problem =
                await db.Lines.AnyAsync(row => row.Phone == number, ct) ? "loop"
                : assignment == null ? "unassigned"
                // Their opt-out counts already, and there is nobody whom it could tell the user about.
                : control != null ? (stranger ? "unknown_sender" : null)
                : policy.Provider != message.Provider ? "disabled"
                : person?.BlockedUtc != null ? "person_blocked"
                : !allowed || (stranger && !await Reaches(assignment.UserId, now, ct)) ? "too_many"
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
                    Channel = MessageChannels.Sms,
                    AssignmentId = problem == null ? assignment!.Id : null,
                    Provider = message.Provider,
                    Account = message.Account,
                    ExternalId = message.MessageId,
                    LineId = line.Id,
                    Sender = sender,
                    Control = control,
                    Payload =
                        problem == null
                            ? new SmsPayload(
                                certain ? message.Text : "",
                                message.Files,
                                message.Control != null || ControlRules.AnsweredByProvider(message.Text),
                                number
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

    // Whether one more unknown sender may write to this user today.
    private Task<bool> Reaches(Guid user, DateTimeOffset now, CancellationToken ct) =>
        ledger.Take(
            "strangers",
            MessageDigests.Subject(digest, user.ToString("N")),
            SmsLedger.Day,
            StrangersPerDay,
            now,
            ct
        );

    // Whether another person wrote to the user and waits for an answer.
    private static Task<bool> IsAsked(MessagesDbContext db, Guid user, CancellationToken ct) =>
        db
            .Conversations.IgnoreQueryFilters()
            .AnyAsync(
                row =>
                    row.UserId == user
                    && row.Channel == MessageChannels.Sms
                    && row.Kind == ConversationEntry.Guest
                    && row.State == ConversationEntry.Open
                    && row.NeedsReview,
                ct
            );

    private static async Task Suppress(
        MessagesDbContext db,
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
        MessagesDbContext db,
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

    private static Task<ParticipantEntry?> Person(
        MessagesDbContext db,
        Guid user,
        string sender,
        CancellationToken ct
    ) =>
        db
            .Participants.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                row =>
                    row.UserId == user
                    && row.Channel == MessageChannels.Sms
                    && row.Digest == sender
                    && row.RemovedUtc == null,
                ct
            );

    // Whether the number wrote to this phone for its present user, or for one before them.
    private static Task<bool> Wrote(
        MessagesDbContext db,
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
