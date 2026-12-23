using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.EditTask;

// The one edit behind an update, a partial edit and a completion.
internal sealed record EditTaskCommand(string Id, string? Etag, TaskEdit Edit) : IRequest<RecordEditResult>;
