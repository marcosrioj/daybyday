namespace DayByDay.Models.Messages.Dtos.Sms;

// The number that sends and receives the user's messages. It belongs to the installation, not to the user.
public sealed record SmsServiceNumberDto(string Number, string Label, bool Suspended);
