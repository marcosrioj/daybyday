namespace DayByDay.Models.Sms.Dtos.Sms;

// The message and where it is. Pending means that the worker sends it next.
public sealed record SmsSendResultDto(
    Guid MessageId,
    Guid ThreadId,
    string State,
    SmsPreviewResultDto Message
);
