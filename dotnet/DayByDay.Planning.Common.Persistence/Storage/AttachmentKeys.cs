namespace DayByDay.Planning.Common.Persistence.Storage;

// Where an attachment's bytes live in the object store. A user's files share one prefix, so removing the account or
// restoring a backup can find every one of them without reading the table.
public static class AttachmentKeys
{
    public const string Root = "attachments/";

    public static string Prefix(Guid userId) => $"{Root}{userId:N}/";

    public static string For(Guid userId, Guid attachmentId) => $"{Prefix(userId)}{attachmentId:N}";
}
