namespace DayByDay.Messages.Business.Conversation.Abstractions;

// What the worker of the host asks for. It knows only when, never what.
public interface IMessageWorkService
{
    // What text messages need for the whole installation.
    Task<bool> Maintain(CancellationToken ct);

    // The users who have something due now, and with old also those who keep something for longer than an admin set.
    Task<Guid[]> Users(bool old, CancellationToken ct);

    // The work of the user that this scope acts for.
    Task<bool> Run(CancellationToken ct);
}
