using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Commands.ReplyEmail;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Commands.ReplySms;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.ReplyMessage;

// The message decides the channel, the account and the people. The caller only writes the words.
internal sealed class ReplyMessageCommandHandler(MessageStore store, MessageRights rights, ISender sender)
    : IRequestHandler<ReplyMessageCommand, MessageSendResultDto>
{
    public async Task<MessageSendResultDto> Handle(ReplyMessageCommand command, CancellationToken ct)
    {
        var (origin, request) = (command.Message, command.Request);
        ChannelRules.One(origin, "messageId");
        await using var db = await store.Open(ct);
        var message =
            origin.Id is { } id
                ? await db.Messages.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
                    ?? throw new ApiErrorException("message_missing", 404)
            : origin.ThreadId is { } thread ? await Newest(db, thread, ct)
            : null;
        var channel = message?.Channel ?? MessageChannels.Email;
        rights.Require(channel, MessageRights.Send);
        if (channel == MessageChannels.Sms)
        {
            return await sender.Send(
                new ReplySmsCommand(
                    message!.ConversationId ?? throw new ApiErrorException("message_thread_missing", 404),
                    request
                ),
                ct
            );
        }
        // The answer shows the people and the subject of the original.
        if (request.Preview)
        {
            rights.Require(channel, MessageRights.Read);
        }
        return await sender.Send(
            new ReplyEmailCommand(new(message?.Id, origin.RemoteId), origin.AccountId, request),
            ct
        );
    }

    // What somebody else wrote comes before the user's own words. A draft is not a message yet.
    private static async Task<MessageEntry> Newest(MessagesDbContext db, Guid thread, CancellationToken ct) =>
        await db.Conversations.AnyAsync(row => row.Id == thread, ct)
            ? await db
                .Messages.AsNoTracking()
                .Where(row => row.ConversationId == thread && row.State != MessageStates.Draft)
                .OrderByDescending(row => row.Direction == MessageEntry.In)
                .ThenByDescending(row => row.CreatedUtc)
                .FirstOrDefaultAsync(ct)
                ?? throw new ApiErrorException("message_missing", 404)
            : throw new ApiErrorException("message_thread_missing", 404);
}
