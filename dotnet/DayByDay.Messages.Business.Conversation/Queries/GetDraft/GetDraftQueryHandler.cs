using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailDraft;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsDraft;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.GetDraft;

internal sealed class GetDraftQueryHandler(MessageStore store, MessageRights rights, ISender sender)
    : IRequestHandler<GetDraftQuery, MessageDraftDto>
{
    public async Task<MessageDraftDto> Handle(GetDraftQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var channel = await MessageStore.Channel(db, query.Id, "message_draft_missing", ct);
        rights.Require(channel, MessageRights.Read);
        return channel == MessageChannels.Sms
            ? await sender.Send(new GetSmsDraftQuery(query.Id), ct)
            : await sender.Send(new GetEmailDraftQuery(query.Id), ct);
    }
}
