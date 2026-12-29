namespace DayByDay.Models.Sms.Dtos.Sms;

// Language is en or fr and decides the fixed words of a message.
public sealed record SmsParticipantRequestDto(string Name, string Number, string Language);
