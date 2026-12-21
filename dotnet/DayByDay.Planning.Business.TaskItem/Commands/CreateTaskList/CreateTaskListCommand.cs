using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateTaskList;

internal sealed record CreateTaskListCommand(string Title) : IRequest<string>;
