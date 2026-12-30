namespace DayByDay.Models.Messages.Dtos.Settings;

// Saves the choices of one scope as a whole. A field that is null follows the wider scope. Version is the one that was read,
// or 0 when nothing was saved yet. Allowed counts for an account only. It needs the version of the notice the first time and
// when the earlier agreement did not cover a use that is turned on.
public sealed record MessageAiRequestDto(
    string Channel,
    Guid? AccountId,
    int Version,
    bool Paused,
    bool Allowed,
    string? NoticeVersion,
    bool? Replies,
    bool? Matching,
    bool? Confirmations,
    bool? Actions,
    bool? Relay,
    bool? Sorting,
    string? Creation,
    bool? Linking,
    bool? Suggestions,
    bool? Notices,
    string? TaskListId,
    string? Zone
);
