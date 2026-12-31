using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Settings;

namespace DayByDay.Messages.Business.Conversation.Abstractions;

// How the user wants their messages handled, whatever the channel. Only the user changes it, in the browser.
public interface IMessageSettingsService
{
    Task<MessageAiDto> Ai(CancellationToken ct);
    Task<bool> ChangeAi(MessageAiRequestDto request, CancellationToken ct);
    Task<bool> ChangeRetention(MessageRetentionRequestDto request, CancellationToken ct);

    // For a backup and its restore: the choices that can move to another installation.
    Task<MessageChoiceDto[]> Choices(CancellationToken ct);
    Task<bool> RestoreChoices(MessageChoiceDto[] choices, CancellationToken ct);

    // What was done with the messages of the last days, and what failed.
    Task<MessageActivityDto> Activity(CancellationToken ct);
}
