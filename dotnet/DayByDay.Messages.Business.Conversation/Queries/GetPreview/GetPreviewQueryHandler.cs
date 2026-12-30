using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailPreview;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsPreview;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.GetPreview;

// Shows a message of either channel before anything is saved or sent.
internal sealed class GetPreviewQueryHandler(MessageRights rights, ISender sender)
    : IRequestHandler<GetPreviewQuery, MessagePreviewResultDto>
{
    public async Task<MessagePreviewResultDto> Handle(GetPreviewQuery query, CancellationToken ct)
    {
        var request = query.Request;
        ChannelRules.One(request.Email, request.Sms);
        if (request.Sms is { } text)
        {
            rights.Require(MessageChannels.Sms, MessageRights.Send);
            rights.RequireTitle(text.IncludeTitle);
            return new(MessageChannels.Sms, await sender.Send(new GetSmsPreviewQuery(text), ct), null);
        }
        rights.Require(MessageChannels.Email, MessageRights.Send);
        return new(
            MessageChannels.Email,
            null,
            await sender.Send(new GetEmailPreviewQuery(request.Email!), ct)
        );
    }
}
