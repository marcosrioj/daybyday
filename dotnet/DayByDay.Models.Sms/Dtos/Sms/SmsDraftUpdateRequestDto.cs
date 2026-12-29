namespace DayByDay.Models.Sms.Dtos.Sms;

public sealed record SmsDraftUpdateRequestDto(int Version, string Text, bool IncludeTitle = false);
