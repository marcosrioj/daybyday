using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ControlSms;

// The opt-out itself counted when the message arrived. Here the consents of this user end, what waits is cancelled and the
// person gets one answer, unless the provider already gave it. START brings nothing back: the person has to agree again,
// and no earlier message is sent.
internal sealed class ControlSmsCommandHandler(
    SmsStore store,
    Letters letters,
    MessageOrders orders,
    SmsOutbox outbox,
    SmsLedger ledger,
    MessageHistory history,
    ILookupDigest digest,
    TimeProvider clock
) : IRequestHandler<ControlSmsCommand, bool>
{
    public async Task<bool> Handle(ControlSmsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await letters.Open(db, new(command.ReceiptId, null), ct) is not { } letter)
        {
            return false;
        }
        var receipt = letter.Receipt;
        var phone = await store.Phone(db, ct);
        var owner = phone?.Digest == receipt.Sender;
        var participant = owner
            ? null
            : await db.Participants.SingleOrDefaultAsync(
                row => row.Digest == receipt.Sender && row.RemovedUtc == null,
                ct
            );
        var route = await store.Current(db, ct);
        if (receipt.Control == ControlRules.Stop && route != null)
        {
            await Withdraw(
                db,
                route.Line,
                receipt,
                owner ? SmsConsents.Choices : [SmsPurposes.Appointments],
                participant,
                ct
            );
            if (owner)
            {
                phone!.Reminders = phone.Commands = phone.Forwarding = phone.Previews = false;
                phone.Version++;
                phone.UpdatedUtc = clock.GetUtcNow();
            }
            await orders.Cancel(
                db,
                new(Recipient: receipt.Sender),
                MessageStates.Suppressed,
                "opted_out",
                ct
            );
        }
        var kind = receipt.Control switch
        {
            ControlRules.Stop => MessageEntry.OptOut,
            ControlRules.Start => MessageEntry.OptIn,
            _ => MessageEntry.Help,
        };
        // The owner learns that a participant opted out, because it ends their messages about every appointment.
        await letters.Keep(
            db,
            letter,
            kind,
            null,
            participant?.Id,
            null,
            null,
            ct,
            !owner && kind != MessageEntry.Help ? kind : null
        );
        if (route != null && !letter.Answered)
        {
            await Answer(db, letter, route, owner ? phone : null, participant, ct);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (kind != MessageEntry.Help)
        {
            var who = owner ? "Your phone" : "A participant";
            await history.Record(
                kind == MessageEntry.OptOut ? "sms_opt_out" : "sms_opt_in",
                "Text messages",
                kind == MessageEntry.OptOut ? $"{who} received them" : $"{who} was opted out",
                kind == MessageEntry.OptOut ? $"{who} opted out" : $"{who} may agree again"
            );
        }
        return true;
    }

    private async Task Withdraw(
        MessagesDbContext db,
        LineEntry line,
        ReceiptEntry receipt,
        string[] purposes,
        ParticipantEntry? participant,
        CancellationToken ct
    )
    {
        foreach (var purpose in purposes)
        {
            // The no of a person who never agreed is a record too, because from then on nobody can answer for them.
            var latest = await store.Latest(db, line, receipt.Sender, purpose, ct);
            if (
                purpose == SmsPurposes.Appointments
                    ? latest is { Granted: false, Method: ConsentEntry.Reply }
                    : latest is not { Granted: true }
            )
            {
                continue;
            }
            db.Consents.Add(
                new()
                {
                    Id = Guid.NewGuid(),
                    UserId = db.UserScope,
                    ParticipantId = participant?.Id,
                    Recipient = receipt.Sender,
                    LineId = line.Id,
                    Generation = line.Generation,
                    Purpose = purpose,
                    Granted = false,
                    Method = ConsentEntry.Reply,
                    Notice = SmsNotice.Version,
                    ObtainedUtc = receipt.CreatedUtc,
                    RecordedUtc = clock.GetUtcNow(),
                }
            );
        }
    }

    // One answer to an opt-out and at most one an hour to a request for help. START needs none, because nothing is sent
    // until the person agrees again.
    private async Task Answer(
        MessagesDbContext db,
        Letter letter,
        SmsStore.Route route,
        PhoneEntry? phone,
        ParticipantEntry? participant,
        CancellationToken ct
    )
    {
        var receipt = letter.Receipt;
        var now = clock.GetUtcNow();
        var number =
            phone != null ? letter.Key.OpenPhone(phone.Id, phone.Number)
            : participant != null ? letter.Key.OpenAddress(participant.Id, participant.Address)
            : null;
        if (number == null)
        {
            return;
        }
        string key;
        string text;
        if (receipt.Control == ControlRules.Stop)
        {
            // The key names the opt-out, so writing the word twice brings one answer.
            var optOut = await store.LastOptOut(db, route.Line, receipt.Sender, ct);
            key = $"goodbye:{receipt.Sender[..32]}:{optOut?.ToUnixTimeMilliseconds()}";
            if (await db.Dispatches.AnyAsync(row => row.Key == key, ct))
            {
                return;
            }
            text =
                participant == null
                    ? WordingRules.OwnerGoodbye
                    : WordingRules.Goodbye(await Sender(db, letter.Key, ct), participant.Language);
        }
        else if (
            receipt.Control == ControlRules.Help
            && await ledger.Take(
                "help",
                MessageDigests.Subject(digest, receipt.Sender),
                TimeSpan.FromHours(1),
                1,
                now,
                ct
            )
        )
        {
            key = $"help:{receipt.Id:N}";
            text =
                participant == null
                    ? WordingRules.OwnerHelp
                    : WordingRules.Help(await Sender(db, letter.Key, ct), participant.Language);
        }
        else
        {
            return;
        }
        outbox.Add(
            db,
            letter.Key,
            route,
            null,
            new(
                key,
                receipt.Control == ControlRules.Stop ? MessageEntry.OptOut : MessageEntry.Help,
                phone != null ? MessageEntry.Owner : MessageEntry.Participant,
                number,
                SmsPolicy.Control,
                SmsPolicy.Control,
                now,
                now.AddHours(1)
            ),
            text,
            null
        );
    }

    // Who the messages to other people are from, or empty after the user took their name or their phone away.
    private async Task<string> Sender(MessagesDbContext db, UserKey key, CancellationToken ct) =>
        await store.Phone(db, ct) is { } phone ? key.OpenSender(phone.Id, phone.SenderName) : "";
}
