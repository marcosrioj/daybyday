namespace DayByDay.Models.Messages.Dtos.Admin;

// A number that was bought and set up at the provider by hand. Number is E.164, PhoneSid and ServiceSid are the provider's
// IDs of the number and of its messaging service. A simulated number needs only a label.
public sealed record SmsLineRequestDto(
    string Provider,
    string Label,
    string? Number = null,
    string? PhoneSid = null,
    string? ServiceSid = null
);
