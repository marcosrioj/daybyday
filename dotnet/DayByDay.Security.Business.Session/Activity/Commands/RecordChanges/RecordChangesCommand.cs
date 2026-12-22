using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;

internal sealed record RecordChangesCommand(RecordedChange Change) : IRequest;
