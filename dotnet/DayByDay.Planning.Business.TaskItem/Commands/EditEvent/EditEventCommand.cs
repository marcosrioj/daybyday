using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.EditEvent;

// The one edit behind an update and a partial edit of an event, of one date of a series or of a whole series.
internal sealed record EditEventCommand(string Id, string? Etag, EventEdit Edit) : IRequest<RecordEditResult>;
