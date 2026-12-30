namespace DayByDay.Models.Messages.Dtos.Email;

// Plain words and conditions that mean the same at every mail service. Unread asks only for what waits unread in the inbox.
public sealed record EmailFindRequestDto(
    string? Text = null,
    bool Unread = false,
    DateTimeOffset? SinceUtc = null,
    int Limit = 20
);
