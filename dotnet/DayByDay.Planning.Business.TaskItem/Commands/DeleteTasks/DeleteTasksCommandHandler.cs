using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteTasks;

// Deletes each task on its own under one operation, so one undo brings the whole batch back.
internal sealed class DeleteTasksCommandHandler(ISender sender, OperationContext ops)
    : IRequestHandler<DeleteTasksCommand, TaskBatchResultDto[]>
{
    public async Task<TaskBatchResultDto[]> Handle(DeleteTasksCommand command, CancellationToken ct)
    {
        using var batch = ops.Begin();
        return await Batch.Each(
            command.Items,
            async (index, item) =>
            {
                var (id, listId, etag) = item ?? throw TaskRules.Incomplete();
                await sender.Send(new DeleteTaskCommand(id, listId, etag), ct);
                return new TaskBatchResultDto(index, id, true);
            },
            (index, item, error) =>
                new(index, item?.Id, false, Error: new(error.Code, error.Message, error.Details))
        );
    }
}
