namespace DayByDay.Planning.Business.TaskItem.Abstractions;

// Lets attachments check a record that lives in another module, such as a question.
public interface IAttachmentOwners
{
    Task<bool> Exists(string kind, Guid id, CancellationToken ct);
}
