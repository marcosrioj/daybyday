using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Commands.SendDraft;
using DayByDay.Messages.Business.Conversation.Email.Commands.SendEmail;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.SendMessage;

// Only an email can go out without a draft. A text message costs money and needs the approval of exactly its text.
internal sealed class SendMessageCommandHandler(MessageRights rights, ISender sender)
    : IRequestHandler<SendMessageCommand, MessageSendResultDto>
{
    public async Task<MessageSendResultDto> Handle(SendMessageCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (request is { Email: not null, Draft: { Id: null, RemoteId: null, AccountId: not null } })
        {
            // Left aside in silence, the email could go out from another address than the one that was named.
            throw ApiErrorException.Rejected(
                "invalid_message",
                "accountId",
                "A new email names its account inside email."
            );
        }
        ChannelRules.One("draft", request.Draft, "email", request.Email);
        if (request.Draft is { } draft)
        {
            return request.Preview
                ? throw ApiErrorException.Rejected(
                    "invalid_message",
                    "preview",
                    "A draft has its preview and its approval already. Read the draft."
                )
                : await sender.Send(new SendDraftCommand(draft, new(request.Approval)), ct);
        }
        rights.Require(MessageChannels.Email, MessageRights.Send);
        // The names of files that only the mailbox has are part of its content.
        if (request.Preview && request.Email!.Attachments?.Any(file => Held(file)) == true)
        {
            rights.Require(MessageChannels.Email, MessageRights.Read);
        }
        return await sender.Send(new SendEmailCommand(request.Email!, request.Approval, request.Preview), ct);
    }

    private static bool Held(Models.Messages.Dtos.Email.EmailAttachmentDto? file) =>
        file is { FileId: not null } or { RemoteId: not null };
}
