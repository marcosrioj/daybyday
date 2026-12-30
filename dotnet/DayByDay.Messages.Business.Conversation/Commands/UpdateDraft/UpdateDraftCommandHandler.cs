using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Commands.CreateDraft;
using DayByDay.Messages.Business.Conversation.Email.Commands.AdoptEmailDraft;
using DayByDay.Messages.Business.Conversation.Email.Commands.UpdateEmailDraft;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Commands.UpdateSmsDraft;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.UpdateDraft;

// Replaces what a draft says. The draft decides the channel, and a request with the fields of another one is refused. A draft
// that only the mailbox has is saved here first.
internal sealed class UpdateDraftCommandHandler(MessageStore store, MessageRights rights, ISender sender)
    : IRequestHandler<UpdateDraftCommand, MessageDraftResultDto>
{
    public async Task<MessageDraftResultDto> Handle(UpdateDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        ChannelRules.One(request.Email, request.Sms);
        ChannelRules.One(command.Draft, "draftId");
        await using var db = await store.Open(ct);
        var channel = await MessageStore.Channel(db, command.Draft.Id, "message_draft_missing", ct);
        rights.Require(channel, MessageRights.Write);
        ChannelRules.Same(channel, request.Email, request.Sms);
        if (request.Sms is { } text)
        {
            rights.RequireTitle(text.IncludeTitle);
            return await sender.Send(new UpdateSmsDraftCommand(command.Draft.Id!.Value, text), ct);
        }
        var (id, email) = (command.Draft.Id, request.Email!);
        if (id == null)
        {
            id = await sender.Send(
                new AdoptEmailDraftCommand(command.Draft.RemoteId!, command.Draft.AccountId),
                ct
            );
            // The caller read it in the mailbox, where a draft has no version. One that was changed here meanwhile has another.
            email = email.Version == 0 ? email with { Version = 1 } : email;
        }
        return CreateDraftCommandHandler.Shown(
            await sender.Send(new UpdateEmailDraftCommand(id.Value, email), ct),
            rights
        );
    }
}
