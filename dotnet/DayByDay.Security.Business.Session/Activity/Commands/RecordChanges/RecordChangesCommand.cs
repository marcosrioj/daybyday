using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;

internal sealed record RecordChangesCommand(
    string Action,
    IEnumerable<string> Targets,
    int Count,
    string? ChangesJson
) : IRequest;
