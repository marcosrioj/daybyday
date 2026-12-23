using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.PatchTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PatchTasks;

// Edits each task on its own under one operation, so one undo reverses the whole batch.
internal sealed class PatchTasksCommandHandler(ISender sender, OperationContext ops)
    : IRequestHandler<PatchTasksCommand, TaskBatchResultDto[]>
{
    public async Task<TaskBatchResultDto[]> Handle(PatchTasksCommand command, CancellationToken ct)
    {
        using var batch = ops.Begin();
        return await Batch.Each(
            command.Items,
            async (index, item) =>
            {
                if (item is not { Id: { } id, Task: { } patch })
                {
                    throw TaskRules.Incomplete();
                }
                return new TaskBatchResultDto(
                    index,
                    id,
                    true,
                    await sender.Send(new PatchTaskCommand(id, patch), ct)
                );
            },
            (index, item, error) =>
                new(index, item?.Id, false, Error: new(error.Code, error.Message, error.Details))
        );
    }
}
