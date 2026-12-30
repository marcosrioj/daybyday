namespace DayByDay.Models.Messages.Dtos.Conversation;

// A file of a saved email. The file itself stays in the mailbox and is read when somebody asks for it.
public sealed record MessageFileDto(Guid Id, string FileName, string ContentType, long Size);
