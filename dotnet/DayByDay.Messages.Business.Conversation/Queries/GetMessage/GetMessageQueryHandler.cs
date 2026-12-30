using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.GetMessage;

// One saved message with all of its text and what became of it. Reading it changes nothing, here and in the mailbox.
internal sealed class GetMessageQueryHandler(MessageStore store, MessageRights rights, MessageViews views)
    : IRequestHandler<GetMessageQuery, MessageDto>
{
    public async Task<MessageDto> Handle(GetMessageQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var message = await db.Messages.AsNoTracking().SingleOrDefaultAsync(row => row.Id == query.Id, ct)
            ?? throw new ApiErrorException("message_missing", 404);
        rights.Require(message.Channel, MessageRights.Read);
        return (await views.Messages(db, await store.Key(ct), [message], ct, whole: true))[0];
    }
}
