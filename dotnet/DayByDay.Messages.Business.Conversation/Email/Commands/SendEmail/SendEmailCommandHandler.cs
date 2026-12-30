using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.Commands.DispatchEmail;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.SendEmail;

// Sends a new email from one mailbox of the user. It is saved before the mailbox is asked, so a lost answer or a restart never
// sends it twice. With Preview nothing is saved or sent.
internal sealed class SendEmailCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    PlannerItems items,
    EmailLetters letters,
    EmailApprovals approvals,
    EmailOutbox outbox,
    EmailHistory history,
    ISender sender,
    TimeProvider clock
) : IRequestHandler<SendEmailCommand, MessageSendResultDto>
{
    public async Task<MessageSendResultDto> Handle(SendEmailCommand command, CancellationToken ct)
    {
        var request = command.Request;
        await using var db = await store.Open(ct);
        var once = EmailOutbox.Key(command.Approval, Guid.NewGuid());
        var session = await mailboxes.Require(request.AccountId, ct);
        session.Use<IEmailSender>();
        var item = await items.Named(request.ItemKind, request.ItemId, ct);
        var letter = await letters.New(session, request, ct);
        if (command.Preview)
        {
            return new(null, null, MessageStates.Draft, null, outbox.Preview(session, letter, ""));
        }
        if (command.Approval != null)
        {
            approvals.Check(command.Approval, letter, session.Id, "");
            // Somebody who did not hear the answer asks again. The approval counts for this email and no other one.
            if (await EmailOutbox.Sent(db, once, ct) is { } known)
            {
                return EmailOutbox.Confirmed(await outbox.Result(known, ct));
            }
        }
        var key = await store.Key(ct);
        ct.ThrowIfCancellationRequested();
        MessageEntry message;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockUser(ct);
            message = await outbox.Send(
                db,
                key,
                await mailboxes.Row(db, mailboxes.Choose(session.Id), ct),
                letter,
                new(once, EmailOutbox.Use, "", clock.GetUtcNow() + EmailOutbox.Life),
                item,
                null,
                null,
                ct
            );
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        await sender.Send(new DispatchEmailCommand(message.Id), CancellationToken.None);
        var result = await outbox.Result(message.Id, CancellationToken.None);
        await history.Sent("messages_send", item, result, letter);
        return EmailOutbox.Confirmed(result);
    }
}
