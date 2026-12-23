using DayByDay.Common.Infrastructure.Telemetry;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;

// Writes one entry for each target. What is the same before and after is left out.
internal sealed record RecordChangesCommand(string Action, string[] Targets, FieldChange[] Changes)
    : IRequest;
