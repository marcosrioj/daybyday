namespace DayByDay.Models.Mail.Dtos.Mail;

// PartId identifies the file within its message and stays stable across reads.
public sealed record MailAttachmentInfoDto(string PartId, string FileName, string ContentType, long Size);
