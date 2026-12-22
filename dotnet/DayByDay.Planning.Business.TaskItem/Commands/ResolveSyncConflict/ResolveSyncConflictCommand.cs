using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.ResolveSyncConflict;

// Keep is "mine" or "theirs". Returns true once the choice is saved.
internal sealed record ResolveSyncConflictCommand(string Kind, string Id, string Keep) : IRequest<bool>;
