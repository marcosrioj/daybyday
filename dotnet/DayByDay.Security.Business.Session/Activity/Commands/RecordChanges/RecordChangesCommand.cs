using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;

internal sealed record RecordChangesCommand(
    string Action,
    string Target,
    bool ViaApi,
    int Count,
    string? ChangesJson
) : IRequest;
