namespace DayByDay.Models.Messages.Dtos.Settings;

// The choices of one scope. Channel is empty for all messages, and AccountId is null for a whole channel. Account is the
// address of a mailbox or the masked number of a phone. Paused is the pause of this scope alone. AllowedUtc is when the user
// let OpenAI read the messages of the account, and Former says that this was before all channels came together, so it covers
// only what was chosen for the account then. Problem is why OpenAI cannot be asked now, or null. TaskList, Zone and Notices
// hold what a new record takes and whether the bell tells the user. Zone is null for texts, because the settings of a phone
// hold its time zone.
public sealed record MessageAiScopeDto(
    string Channel,
    Guid? AccountId,
    string? Provider,
    string? Account,
    bool Paused,
    DateTimeOffset? AllowedUtc,
    bool Former,
    string? Model,
    string? Effort,
    string? Problem,
    MessageAiOperationDto[] Operations,
    MessageAiValueDto TaskList,
    MessageAiValueDto? Zone,
    MessageAiValueDto Notices,
    int Version
);
