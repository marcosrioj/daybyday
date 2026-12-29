namespace DayByDay.Models.Sms.Dtos.Sms;

// A message that arrives in simulation, from the user's phone or from a participant's.
public sealed record SmsSimulationRequestDto(string Text, Guid? ParticipantId = null);
