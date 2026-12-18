using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Common.Domain.BusinessRules.TaskItem;
using DayByDay.Planning.Common.Domain.Models;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateTaskItem;

public sealed class TaskItemsCreateTaskItemCommandHandler(
    PlanningDbContext dbContext,
    Vault vault,
    TimeProvider clock
) : IRequestHandler<TaskItemsCreateTaskItemCommand, Guid>
{
    public async Task<Guid> Handle(TaskItemsCreateTaskItemCommand command, CancellationToken ct)
    {
        var request = command.Request;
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
        if (content.Version != 0 || !TaskRules.Valid(content))
        {
            throw new ApiErrorException("invalid_item");
        }

        LocalTaskFixture.RequireEnabled();
        var first = content with { Version = 1 };
        var existing = await dbContext
            .Items.AsNoTracking()
            .Where(item => item.Id == first.Id)
            .Select(item => new { item.Version, item.Payload })
            .FirstOrDefaultAsync(ct);

        if (existing is not null)
        {
            // The client supplies the ID. Only an identical retry of the first write is idempotent.
            if (
                existing.Version != 1
                || vault.Decrypt<TaskItemContent>($"item/{first.Id}/1", existing.Payload) != first
            )
            {
                throw ApiErrorException.Conflict;
            }

            return first.Id;
        }

        dbContext.Items.Add(
            new Item
            {
                Id = first.Id,
                Version = first.Version,
                CreatedUtc = clock.GetUtcNow(),
                Payload = vault.Encrypt($"item/{first.Id}/{first.Version}", first),
            }
        );
        await dbContext.SaveChangesAsync(ct);
        return first.Id;
    }
}
