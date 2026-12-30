namespace DayByDay.Models.Messages.Dtos.Conversation;

// What a text would change in a task or an event. Only what is different has a value. Date moves it for the whole day, and
// Note goes to the end of its description. Version is the one of the record that the change was compared with, and a
// decision about the change sends it back.
public sealed record MessageChangeDto(
    string Version,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    DateOnly? Date,
    string? Location,
    string? Note
);
