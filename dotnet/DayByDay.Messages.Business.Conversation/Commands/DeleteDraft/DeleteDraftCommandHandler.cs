using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Commands.AdoptEmailDraft;
using DayByDay.Messages.Business.Conversation.Email.Commands.DeleteEmailDraft;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Commands.DeleteSmsDraft;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.DeleteDraft;

// A draft of an email is thrown away in the mailbox too, which is why it needs the same permission as sending.
internal sealed class DeleteDraftCommandHandler(MessageStore store, MessageRights rights, ISender sender)
    : IRequestHandler<DeleteDraftCommand, bool>
{
    public async Task<bool> Handle(DeleteDraftCommand command, CancellationToken ct)
    {
        ChannelRules.One(command.Draft, "draftId");
        await using var db = await store.Open(ct);
        var channel = await MessageStore.Channel(db, command.Draft.Id, "message_draft_missing", ct);
        if (channel == MessageChannels.Sms)
        {
            rights.Require(channel, MessageRights.Write);
            return await sender.Send(new DeleteSmsDraftCommand(command.Draft.Id!.Value), ct);
        }
        rights.Require(channel, MessageRights.Send);
        var id = command.Draft.Id
            ?? await sender.Send(
                new AdoptEmailDraftCommand(command.Draft.RemoteId!, command.Draft.AccountId),
                ct
            );
        return await sender.Send(new DeleteEmailDraftCommand(id), ct);
    }
}
