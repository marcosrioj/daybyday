using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.CompleteIdempotencyKey;

internal sealed class CompleteIdempotencyKeyCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user
) : IRequestHandler<CompleteIdempotencyKeyCommand, bool>
{
    public async Task<bool> Handle(CompleteIdempotencyKeyCommand command, CancellationToken ct)
    {
        var owner = user.UserId;
        var name = McpIdempotencyRules.Stored(command.Key);
        // A reply too large to keep is dropped. A retry then asks the caller to check the record.
        var reply = command.Reply.Length <= McpIdempotencyRules.MaxResultLength ? command.Reply : null;
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            return await db
                    .McpIdempotency.Where(row => row.UserId == owner && row.Key == name)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.Result, reply), ct) > 0;
        }
        catch (Exception error) when (McpIdempotencyRules.StorageFailed(error))
        {
            throw McpIdempotencyRules.Unavailable;
        }
    }
}
