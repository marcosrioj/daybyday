using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.Commands.EditTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetTaskCompletion;

internal sealed class SetTaskCompletionCommandHandler(TaskStore store, ISender sender)
    : IRequestHandler<SetTaskCompletionCommand, string>
{
    public async Task<string> Handle(SetTaskCompletionCommand command, CancellationToken ct)
    {
        var request = command.Request;
        await using (var db = await store.Open(ct))
        {
            var row = await store.FindTask(db, command.Id, false, ct) ?? throw TaskStore.Missing();
            var list = await store.FindList(db, request.ListId, false, ct);
            if (list == null || list.Id != row.ListId)
            {
                throw TaskStore.Missing();
            }
            // A repeating task can have moved to another date since the caller read it.
            if (!Etags.Matches(request.Etag, row.Version) || row.DueDate != request.DueDate)
            {
                throw ApiErrorException.Conflict;
            }
        }
        var edit = new EditTaskCommand(
            command.Id,
            request.Etag,
            TaskEdit.Completion(request.Completed),
            "task_completion",
            request.Completed ? "complete" : "reopen"
        );
        return (await sender.Send(edit, ct)).Id;
    }
}
