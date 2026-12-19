using DayByDay.Models.Mail.Dtos.Mail;

namespace DayByDay.Mail.Business.Message.Abstractions;

public interface IMailService
{
    Task<MailStatusDto> Status(CancellationToken ct);
    Task<string> SendMessage(MailSendRequestDto request, CancellationToken ct);
    Task<bool> Configure(MailSettingsRequestDto request, CancellationToken ct);
    Task<bool> Watch(CancellationToken ct);
    Task<bool> StopWatch(CancellationToken ct);
    Task<bool> Receive(MailPushRequestDto request, string? authorization, CancellationToken ct);
}
