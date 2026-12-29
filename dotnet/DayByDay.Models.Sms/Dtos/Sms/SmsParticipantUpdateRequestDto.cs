namespace DayByDay.Models.Sms.Dtos.Sms;

// Leave Number out to keep it. Another number needs a consent of its own.
public sealed record SmsParticipantUpdateRequestDto(
    int Version,
    string? Name,
    string Language,
    string? Number = null
);
