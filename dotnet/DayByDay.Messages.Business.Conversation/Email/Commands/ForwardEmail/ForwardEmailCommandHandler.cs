using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.Commands.DispatchEmail;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ForwardEmail;

// Passes one email on with its headers, its text and, when the user wants them, its files. It starts a conversation of its own,
// so the people of the original do not see it.
internal sealed class ForwardEmailCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailAccounts accounts,
    EmailLetters letters,
    EmailApprovals approvals,
    EmailOutbox outbox,
    EmailHistory history,
    ISender sender,
    TimeProvider clock
) : IRequestHandler<ForwardEmailCommand, MessageSendResultDto>
{
    public async Task<MessageSendResultDto> Handle(ForwardEmailCommand command, CancellationToken ct)
    {
        var request = command.Request;
        await using var db = await store.Open(ct);
        var once = EmailOutbox.Key(request.Approval, Guid.NewGuid());
        var session = await accounts.Of(command.Origin, command.AccountId, ct);
        session.Use<IEmailSender>();
        var parent = await letters.Parent(session, command.Origin, ct);
        var letter = await letters.Forward(session, parent, request, ct);
        if (request.Preview)
        {
            return new(null, null, MessageStates.Draft, null, outbox.Preview(session, letter, ""));
        }
        if (request.Approval != null)
        {
            approvals.Check(request.Approval, letter, session.Id, "");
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
                null,
                null,
                null,
                ct
            );
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        await sender.Send(new DispatchEmailCommand(message.Id), CancellationToken.None);
        var result = await outbox.Result(message.Id, CancellationToken.None);
        await history.Sent("messages_forward", null, result, letter);
        return EmailOutbox.Confirmed(result);
    }
}
