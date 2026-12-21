using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CompleteTaskDay;

internal sealed class CompleteTaskDayCommandHandler(TaskStore store)
    : IRequestHandler<CompleteTaskDayCommand, string>
{
    public Task<string> Handle(CompleteTaskDayCommand request, CancellationToken ct) =>
        store.CompleteDay(request.Id, request.Request, ct);
}
