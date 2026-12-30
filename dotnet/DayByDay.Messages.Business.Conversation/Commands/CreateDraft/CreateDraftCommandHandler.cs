using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Commands.CreateEmailDraft;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Commands.CreateSmsDraft;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.CreateDraft;

// Saves a draft on the channel that the request is for. Each channel has fields of its own, so exactly one of them is set.
internal sealed class CreateDraftCommandHandler(MessageRights rights, ISender sender)
    : IRequestHandler<CreateDraftCommand, MessageDraftResultDto>
{
    public async Task<MessageDraftResultDto> Handle(CreateDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        ChannelRules.One(request.Email, request.Sms);
        if (request.Sms is { } text)
        {
            rights.Require(MessageChannels.Sms, MessageRights.Write);
            rights.RequireTitle(text.IncludeTitle);
            return await sender.Send(new CreateSmsDraftCommand(text), ct);
        }
        rights.Require(MessageChannels.Email, MessageRights.Write);
        return Shown(await sender.Send(new CreateEmailDraftCommand(request.Email!), ct), rights);
    }

    // A draft that answers an email repeats its subject and its people.
    internal static MessageDraftResultDto Shown(MessageDraftResultDto draft, MessageRights rights) =>
        rights.May(MessageChannels.Email, MessageRights.Read) ? draft : draft with { Preview = null };
}
