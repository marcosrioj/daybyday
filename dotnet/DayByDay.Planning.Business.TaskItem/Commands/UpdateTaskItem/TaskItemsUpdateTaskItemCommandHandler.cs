using System.Net;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Common.Domain.BusinessRules.TaskItem;
using DayByDay.Planning.Common.Domain.Models;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateTaskItem;

public sealed class TaskItemsUpdateTaskItemCommandHandler(
    PlanningDbContext dbContext,
    Vault vault,
    TimeProvider clock
) : IRequestHandler<TaskItemsUpdateTaskItemCommand, Guid>
{
    public async Task<Guid> Handle(TaskItemsUpdateTaskItemCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (command.Id != request.Id || request.Version <= 0)
        {
            throw new ApiErrorException("invalid_id");
        }

        var content = new TaskItemContent(
            request.Id,
            request.Title,
            request.Description,
            request.ListName,
            request.Tags,
            request.Priority,
            request.DueDate,
            request.StartUtc?.ToUniversalTime(),
            request.EndUtc?.ToUniversalTime(),
            request.Kind,
            request.Recurrence,
            request.Completed,
            request.Archived,
            request.Version
        );
        if (!TaskRules.Valid(content))
        {
            throw new ApiErrorException("invalid_item");
        }

        LocalTaskFixture.RequireEnabled();
        var item = await dbContext.Items.FirstOrDefaultAsync(row => row.Id == command.Id, ct)
            ?? throw new ApiErrorException("not_found", (int)HttpStatusCode.NotFound);
        var original = vault.Decrypt<TaskItemContent>($"item/{item.Id}/{item.Version}", item.Payload);
        if (item.Version != content.Version || original.Kind != content.Kind)
        {
            throw ApiErrorException.Conflict;
        }

        var next = NextOccurrence(original, content);
        if (next is not null && !await PreviouslyCompleted(item.Id, ct))
        {
            AddOccurrence(next);
        }

        Apply(item, original, content);
        await dbContext.SaveChangesAsync(ct);
        return item.Id;
    }

    private void Apply(Item item, TaskItemContent original, TaskItemContent content)
    {
        dbContext.History.Add(
            new Revision
            {
                Id = item.Id,
                Version = item.Version,
                Payload = vault.Encrypt($"history/{item.Id}/{item.Version}", original),
            }
        );
        item.Version++;
        item.Payload = vault.Encrypt(
            $"item/{item.Id}/{item.Version}",
            content with
            {
                Version = item.Version,
            }
        );
    }

    private static TaskItemContent? NextOccurrence(TaskItemContent original, TaskItemContent content)
    {
        try
        {
            return TaskRules.Next(original, content);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ApiErrorException("invalid_item");
        }
    }

    private void AddOccurrence(TaskItemContent next)
    {
        dbContext.Items.Add(
            new Item
            {
                Id = next.Id,
                Version = next.Version,
                CreatedUtc = clock.GetUtcNow(),
                Payload = vault.Encrypt($"item/{next.Id}/{next.Version}", next),
            }
        );
    }

    private async Task<bool> PreviouslyCompleted(Guid id, CancellationToken ct)
    {
        // Completion is encrypted. Examine prior revisions in order and stop at the first match.
        var history = dbContext
            .History.AsNoTracking()
            .Where(row => row.Id == id)
            .OrderByDescending(row => row.Version)
            .Select(row => new { row.Version, row.Payload });

        await foreach (var row in history.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (vault.Decrypt<TaskItemContent>($"history/{id}/{row.Version}", row.Payload).Completed)
            {
                return true;
            }
        }

        return false;
    }
}
