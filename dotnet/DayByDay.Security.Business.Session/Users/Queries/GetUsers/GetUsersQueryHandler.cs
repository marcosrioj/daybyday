using DayByDay.Models.Security.Dtos.Users;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users.Queries.GetUsers;

internal sealed class GetUsersQueryHandler(IDbContextFactory<SecurityDbContext> factory, UserOptions options)
    : IRequestHandler<GetUsersQuery, UserPageDto>
{
    public async Task<UserPageDto> Handle(GetUsersQuery query, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db
            .Users.AsNoTracking()
            .OrderBy(user => user.CreatedUtc)
            .ThenBy(user => user.Id)
            .Select(user => new UserDto(
                user.Id,
                user.Email,
                user.Role,
                user.CreatedUtc,
                user.LastSeenUtc,
                user.DisabledUtc
            ))
            .Take(500)
            .ToListAsync(ct);
        return new UserPageDto([.. rows], options.SignupOpen, options.MaxMembers, options.SignupsPerHour);
    }
}
