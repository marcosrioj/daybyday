using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailMessage;
using DayByDay.Messages.Business.Conversation.Queries.GetMessage;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.ReadMessage;

internal sealed class ReadMessageQueryHandler(MessageRights rights, ISender sender)
    : IRequestHandler<ReadMessageQuery, MessageReadDto>
{
    public async Task<MessageReadDto> Handle(ReadMessageQuery query, CancellationToken ct)
    {
        var name = query.Message;
        ChannelRules.One(name, "messageId");
        if (name.Id is { } id)
        {
            return new(await sender.Send(new GetMessageQuery(id), ct), null);
        }
        rights.Require(MessageChannels.Email, MessageRights.Read);
        return new(null, await sender.Send(new GetEmailMessageQuery(name.RemoteId!, name.AccountId), ct));
    }
}
