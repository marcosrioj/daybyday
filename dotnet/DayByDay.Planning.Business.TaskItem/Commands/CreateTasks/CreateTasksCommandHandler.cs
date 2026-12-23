using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.CreateTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateTasks;

// Creates each task on its own under one operation, so one undo reverses the whole batch.
internal sealed class CreateTasksCommandHandler(ISender sender, OperationContext ops)
    : IRequestHandler<CreateTasksCommand, TaskBatchResultDto[]>
{
    public async Task<TaskBatchResultDto[]> Handle(CreateTasksCommand command, CancellationToken ct)
    {
        using var batch = ops.Begin();
        return await Batch.Each(
            command.Items,
            async (index, item) =>
            {
                var task = item?.Task ?? throw TaskRules.Incomplete();
                var id = await sender.Send(new CreateTaskCommand(task), ct);
                return new TaskBatchResultDto(index, id, true, Existing: ops.Existing ? true : null);
            },
            (index, _, error) => new(index, null, false, Error: new(error.Code, error.Message, error.Details))
        );
    }
}
