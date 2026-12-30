namespace DayByDay.Models.Messages.Dtos.Email;

// What was found in one mailbox, the newest first. Problem says why a mailbox could not be asked.
public sealed record EmailFindDto(Guid AccountId, string? Problem, EmailSummaryDto[] Messages, bool HasMore);
