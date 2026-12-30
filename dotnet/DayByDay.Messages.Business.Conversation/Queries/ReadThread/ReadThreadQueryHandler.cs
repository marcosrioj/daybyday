using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailThread;
using DayByDay.Messages.Business.Conversation.Queries.GetThread;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.ReadThread;

internal sealed class ReadThreadQueryHandler(MessageRights rights, ISender sender)
    : IRequestHandler<ReadThreadQuery, MessageThreadReadDto>
{
    public async Task<MessageThreadReadDto> Handle(ReadThreadQuery query, CancellationToken ct)
    {
        var name = query.Thread;
        ChannelRules.One(name, "threadId");
        if (name.Id is { } id)
        {
            return new(await sender.Send(new GetThreadQuery(id, query.Offset), ct), null);
        }
        if (query.Offset != 0)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "offset",
                "The mailbox names the earlier messages in earlierRemoteIds. Read them one by one."
            );
        }
        rights.Require(MessageChannels.Email, MessageRights.Read);
        return new(null, await sender.Send(new GetEmailThreadQuery(name.RemoteId!, name.AccountId), ct));
    }
}
