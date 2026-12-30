namespace DayByDay.Models.Messages.Dtos.Settings;

// A setting that a narrower scope can replace. Choice is what this scope saved, and Value what counts.
public sealed record MessageAiValueDto(string? Choice, string? Value, string Origin);
