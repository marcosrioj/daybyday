namespace DayByDay.Models.Messages.Dtos.Settings;

// What a user chose for OpenAI in one scope, as a backup keeps it. An empty Channel stands for all messages. Provider and
// Address name one mailbox. That the user let OpenAI read an account is not part of it: they decide that again.
public sealed record MessageChoiceDto(
    string Channel,
    string? Provider,
    string? Address,
    bool Paused,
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
    string? Zone,
    int? UnlinkedKeepDays = null
);
