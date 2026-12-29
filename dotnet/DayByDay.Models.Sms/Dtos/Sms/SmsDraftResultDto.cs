namespace DayByDay.Models.Sms.Dtos.Sms;

// A saved draft and the message it would send.
public sealed record SmsDraftResultDto(Guid Id, Guid ThreadId, int Version, SmsPreviewResultDto Preview);
