namespace DayByDay.Models.Messages.Dtos.Sms;

// The one-time code. It goes to the provider that checks it and is not stored or logged. Zone is the time zone of the
// person's browser, which counts until they choose another one.
public sealed record SmsVerificationCheckRequestDto(string Code, string Zone);
