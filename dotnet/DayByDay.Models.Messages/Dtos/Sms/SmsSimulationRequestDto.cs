namespace DayByDay.Models.Messages.Dtos.Sms;

// A message that arrives in simulation: from a participant, from a sender that the user never texted, or without either from
// the user's own phone. Number is a fictional number, or a short code or name such as a company uses.
public sealed record SmsSimulationRequestDto(string Text, Guid? ParticipantId = null, string? Number = null);
