using DayByDay.Models.Security.Dtos.Encryption;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Encryption.Queries.GetEncryption;

internal sealed class GetEncryptionQueryHandler(
    IDbContextFactory<SecurityDbContext> factory,
    UserKeys keys,
    ICurrentUser user,
    TimeProvider clock
) : IRequestHandler<GetEncryptionQuery, EncryptionDto>
{
    public async Task<EncryptionDto> Handle(GetEncryptionQuery query, CancellationToken ct)
    {
        var owner = user.UserId;
        await using var db = await factory.CreateDbContextAsync(ct);
        var state = await db
            .Users.AsNoTracking()
            .Where(row => row.Id == owner)
            .OrderBy(row => row.Id)
            .Select(row => new { row.EncryptionKey, row.KeyChangedUtc })
            .Take(1)
            .SingleOrDefaultAsync(ct);
        return state?.EncryptionKey is not { } stored
            ? new EncryptionDto(false)
            : new EncryptionDto(
                true,
                state.KeyChangedUtc,
                EncryptionRules.NextChange(state.KeyChangedUtc, clock.GetUtcNow()),
                keys.Opens(owner, stored)
            );
    }
}
