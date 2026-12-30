namespace DayByDay.Models.Messages.Dtos.Conversation;

// Something that an account cannot do now. Reason is a stable code: unsupported when the service cannot do it, disconnected
// when the account is gone, permission when the user did not allow it at the service, not_allowed when they did not allow it
// to this assistant, not_set_up when an admin has to do something first, or not_kept when it needs saved mail.
public sealed record MessageBlockedDto(string Name, string Reason);
