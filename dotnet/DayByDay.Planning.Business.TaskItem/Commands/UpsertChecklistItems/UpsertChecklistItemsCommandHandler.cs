using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpsertChecklistItems;

internal sealed class UpsertChecklistItemsCommandHandler(TaskStore store)
    : IRequestHandler<UpsertChecklistItemsCommand, string>
{
    public Task<string> Handle(UpsertChecklistItemsCommand request, CancellationToken ct) =>
        Run(store, request, ct);

    private static async Task<string> Run(
        TaskStore store,
        UpsertChecklistItemsCommand request,
        CancellationToken ct
    ) => string.Join('|', await store.UpsertItems(request.TaskId, request.Etag, request.Items, ct));
}
