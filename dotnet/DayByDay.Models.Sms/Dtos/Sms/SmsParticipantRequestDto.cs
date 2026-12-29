namespace DayByDay.Models.Sms.Dtos.Sms;

// The number of a person to text. Nobody is registered first: the number is kept so that an answer finds its conversation
// and an opt-out holds. Name is for the user only and may be missing. Language is en or fr and decides the fixed words of a
// message. A number that is on the list already stays the same participant.
public sealed record SmsParticipantRequestDto(string Number, string Language, string? Name = null);
