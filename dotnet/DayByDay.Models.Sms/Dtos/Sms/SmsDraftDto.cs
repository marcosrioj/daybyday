namespace DayByDay.Models.Sms.Dtos.Sms;

// A saved draft with the words that its owner wrote, and the message it would send now with its approval.
public sealed record SmsDraftDto(
    Guid Id,
    Guid ThreadId,
    string Text,
    bool IncludeTitle,
    int Version,
    SmsPreviewResultDto Preview
);
