namespace DayByDay.Models.Messages.Dtos.Settings;

// PreviousDays protects a change made from another browser since the page opened.
public sealed record MessageRetentionRequestDto(int Days, int PreviousDays);
