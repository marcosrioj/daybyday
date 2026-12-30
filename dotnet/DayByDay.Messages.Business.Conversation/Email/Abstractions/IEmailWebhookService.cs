using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Messages.Business.Conversation.Email.Abstractions;

// What a mail service reports by itself. It throws access_denied for a request that the service did not sign.
public interface IEmailWebhookService
{
    Task<bool> Receive(EmailPushRequestDto request, string? authorization, CancellationToken ct);
}
