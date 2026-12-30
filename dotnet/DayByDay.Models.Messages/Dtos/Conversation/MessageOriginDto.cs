namespace DayByDay.Models.Messages.Dtos.Conversation;

// How the planner names this message as the source of a task or event. A record that is made with both values is never made a
// second time.
public sealed record MessageOriginDto(string Provider, string ExternalId);
