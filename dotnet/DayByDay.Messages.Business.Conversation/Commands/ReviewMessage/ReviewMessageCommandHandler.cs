using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.ReviewMessage;

// The owner read a message that belongs to no conversation. It leaves the review list and stays saved for its time.
internal sealed class ReviewMessageCommandHandler(MessageStore store, MessageRights rights)
    : IRequestHandler<ReviewMessageCommand, bool>
{
    public async Task<bool> Handle(ReviewMessageCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        rights.Require(
            await MessageStore.Channel(db, command.Id, "message_missing", ct),
            MessageRights.Write
        );
        await db
            .Messages.Where(row => row.Id == command.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.NeedsReview, false), ct);
        return true;
    }
}
