using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Queries.GetMailboxDraft;
using DayByDay.Messages.Business.Conversation.Queries.GetDraft;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.ReadDraft;

internal sealed class ReadDraftQueryHandler(MessageRights rights, ISender sender)
    : IRequestHandler<ReadDraftQuery, MessageDraftReadDto>
{
    public async Task<MessageDraftReadDto> Handle(ReadDraftQuery query, CancellationToken ct)
    {
        var name = query.Draft;
        ChannelRules.One(name, "draftId");
        if (name.Id is { } id)
        {
            return new(await sender.Send(new GetDraftQuery(id), ct), null);
        }
        rights.Require(MessageChannels.Email, MessageRights.Read);
        return new(null, await sender.Send(new GetMailboxDraftQuery(name.RemoteId!, name.AccountId), ct));
    }
}
