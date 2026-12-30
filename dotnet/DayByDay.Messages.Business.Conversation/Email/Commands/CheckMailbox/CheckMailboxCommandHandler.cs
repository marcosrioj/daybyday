using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CheckMailbox;

// The worker looks. This only says that it should, so that a page never waits for the mailbox.
internal sealed class CheckMailboxCommandHandler(MessageStore store, Mailboxes mailboxes, TimeProvider clock)
    : IRequestHandler<CheckMailboxCommand, bool>
{
    public async Task<bool> Handle(CheckMailboxCommand command, CancellationToken ct)
    {
        var mailbox = mailboxes.Choose(command.AccountId);
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        return await db
                .Mailboxes.Where(row => row.Id == mailbox.Id && row.CheckUtc != null)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.CheckUtc, now), ct) == 1;
    }
}
