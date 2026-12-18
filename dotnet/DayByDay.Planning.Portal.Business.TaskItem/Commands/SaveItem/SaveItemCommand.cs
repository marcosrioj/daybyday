namespace DayByDay.Planning;

public sealed record SaveItemCommand(TaskItemDto Value, bool Create) : IRequest<Guid>;
public sealed class SaveItemCommandHandler(PlanningDb db, Vault vault, TimeProvider clock) : IRequestHandler<SaveItemCommand, Guid>
{
    private void Add(TaskItemDto dto) => db.Items.Add(new Item
    {
        Id = dto.Id,
        Version = 1,
        CreatedUtc = clock.GetUtcNow(),
        Payload = vault.Encrypt($"item/{dto.Id}/1", dto with { Version = 1 })
    });

    public async Task<Guid> Handle(SaveItemCommand command, CancellationToken ct)
    {
        var dto = command.Value;
        if (!TaskRules.Valid(dto) || command.Create != (dto.Version == 0))
            throw new ApiErrorException("invalid_item");
        var row = await db.Items.SingleOrDefaultAsync(x => x.Id == dto.Id, ct);
        if (row == null)
        {
            if (!command.Create)
                throw new ApiErrorException("not_found", 404);
            Add(dto);
        }
        else
        {
            var old = vault.Decrypt<TaskItemDto>($"item/{row.Id}/{row.Version}", row.Payload);
            if (command.Create && old == dto with
            {
                Version = 1
            })
                return dto.Id;
            if (row.Version != dto.Version || old.Kind != dto.Kind)
                throw ApiErrorException.Conflict;
            db.History.Add(new(row.Id, row.Version, vault.Encrypt($"history/{row.Id}/{row.Version}", old)));
            row.Version++;
            row.Payload = vault.Encrypt($"item/{row.Id}/{row.Version}", dto with
            {
                Version = row.Version
            });
            // Only the first completion of this occurrence can advance the series.
            if (TaskRules.Next(old, dto) is { } next && !await PreviouslyCompleted(row.Id, ct))
                Add(next);
        }
        await db.SaveChangesAsync(ct);
        return dto.Id;
    }

    private async Task<bool> PreviouslyCompleted(Guid id, CancellationToken ct)
    {
        var query = db.History.AsNoTracking().Where(x => x.Id == id).OrderByDescending(x => x.Version).Select(x => new { x.Version, x.Payload });
        await foreach (var x in query.AsAsyncEnumerable().WithCancellation(ct))
            if (vault.Decrypt<TaskItemDto>($"history/{id}/{x.Version}", x.Payload).Completed)
                return true;
        return false;
    }
}
