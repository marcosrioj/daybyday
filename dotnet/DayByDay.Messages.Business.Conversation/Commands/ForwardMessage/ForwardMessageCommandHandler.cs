using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Commands.ForwardEmail;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.ForwardMessage;

// Only an email can be passed on with its headers and files.
internal sealed class ForwardMessageCommandHandler(MessageStore store, MessageRights rights, ISender sender)
    : IRequestHandler<ForwardMessageCommand, MessageSendResultDto>
{
    public async Task<MessageSendResultDto> Handle(ForwardMessageCommand command, CancellationToken ct)
    {
        var origin = command.Message;
        ChannelRules.One(origin, "messageId");
        await using var db = await store.Open(ct);
        var channel = await MessageStore.Channel(db, origin.Id, "message_missing", ct);
        rights.Require(channel, MessageRights.Send);
        if (channel != MessageChannels.Email)
        {
            throw ChannelRules.Unsupported("messageId", "Only an email can be forwarded.");
        }
        if (command.Request.Preview)
        {
            rights.Require(channel, MessageRights.Read);
        }
        return await sender.Send(
            new ForwardEmailCommand(new(origin.Id, origin.RemoteId), origin.AccountId, command.Request),
            ct
        );
    }
}
