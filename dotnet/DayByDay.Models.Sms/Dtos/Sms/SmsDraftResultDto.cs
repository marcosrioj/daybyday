namespace DayByDay.Models.Sms.Dtos.Sms;

// A saved draft, the participant it is for and the message it would send.
public sealed record SmsDraftResultDto(
    Guid Id,
    Guid ThreadId,
    Guid ParticipantId,
    int Version,
    SmsPreviewResultDto Preview
);
