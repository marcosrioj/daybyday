namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// Changes where messages are in the mailbox and how they are marked. Nothing here deletes a message for good.
internal interface IEmailOrganizer : IEmailProvider
{
    Task Modify(string token, string[] messages, string[] add, string[] remove, CancellationToken ct);
    Task ModifyThread(string token, string id, string[] add, string[] remove, CancellationToken ct);
    Task Trash(string token, bool thread, string id, bool trashed, CancellationToken ct);
}
