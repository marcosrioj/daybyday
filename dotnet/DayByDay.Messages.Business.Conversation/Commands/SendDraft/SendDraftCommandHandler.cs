using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Commands.AdoptEmailDraft;
using DayByDay.Messages.Business.Conversation.Email.Commands.SendEmailDraft;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Commands.SendSmsDraft;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.SendDraft;

// Sends a draft on its own channel and from its own account.
internal sealed class SendDraftCommandHandler(MessageStore store, MessageRights rights, ISender sender)
    : IRequestHandler<SendDraftCommand, MessageSendResultDto>
{
    public async Task<MessageSendResultDto> Handle(SendDraftCommand command, CancellationToken ct)
    {
        ChannelRules.One(command.Draft, "draftId");
        await using var db = await store.Open(ct);
        var channel = await MessageStore.Channel(db, command.Draft.Id, "message_draft_missing", ct);
        rights.Require(channel, MessageRights.Send);
        var approval = command.Request.Approval;
        if (channel == MessageChannels.Sms)
        {
            return await sender.Send(new SendSmsDraftCommand(command.Draft.Id!.Value, approval), ct);
        }
        var id = command.Draft.Id
            ?? await sender.Send(
                new AdoptEmailDraftCommand(command.Draft.RemoteId!, command.Draft.AccountId),
                ct
            );
        return await sender.Send(new SendEmailDraftCommand(id, approval), ct);
    }
}
