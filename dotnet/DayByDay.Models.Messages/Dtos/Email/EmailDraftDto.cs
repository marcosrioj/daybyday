namespace DayByDay.Models.Messages.Dtos.Email;

// A draft as the mailbox has it now. DraftId is the same draft here, or null when it was only written there.
public sealed record EmailDraftDto(string RemoteDraftId, Guid? DraftId, EmailMessageDto Message);
