namespace DayByDay.Models.Messages.Dtos.Email;

// PartId identifies the file within its message and stays stable across reads.
public sealed record EmailAttachmentInfoDto(string PartId, string FileName, string ContentType, long Size);
