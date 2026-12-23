using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Queries.HasReadMemory;

// The memory is the user's questions and answers, so only a call that lists, searches or opens them counts. The activity
// already holds every call and answers this without a column of its own. It knows an assistant by its name: two
// connections with one name share a read, and so do two conversations of one assistant.
internal sealed class HasReadMemoryQueryHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user,
    TimeProvider clock
) : IRequestHandler<HasReadMemoryQuery, bool>
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(60);
    private static readonly string[] Reads = ["questions_list", "question_get"];

    public async Task<bool> Handle(HasReadMemoryQuery query, CancellationToken ct)
    {
        var since = clock.GetUtcNow() - Window;
        var agent = user.Agent;
        await using var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = user.UserId;
        return await db
            .Activity.AsNoTracking()
            .Where(row =>
                row.StartedUtc >= since
                && row.Source == "mcp"
                && row.Agent == agent
                && row.Status == "succeeded"
                && Reads.Contains(row.Action)
            )
            .OrderByDescending(row => row.StartedUtc)
            .Select(row => row.Id)
            .Take(1)
            .AnyAsync(ct);
    }
}
