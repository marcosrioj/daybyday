using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.RenameTaskList;

internal sealed record RenameTaskListCommand(string Id, string Title) : IRequest<string>;
