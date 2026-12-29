namespace DayByDay.Models.Sms.Dtos.Sms;

// Blocks a person, whose texts are not kept from then on, or ends that.
public sealed record SmsBlockRequestDto(bool Blocked);
