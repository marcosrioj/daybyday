using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteTask;

internal sealed record DeleteTaskCommand(string Id, string ListId, string Etag) : IRequest<bool>;
