namespace DayByDay.Models.Messages.Dtos.Email;

// Messages holds the newest messages in date order. Read the earlier ones by their ID.
public sealed record EmailThreadDto(
    string RemoteThreadId,
    int MessageCount,
    EmailMessageDto[] Messages,
    string[] EarlierRemoteIds
);
