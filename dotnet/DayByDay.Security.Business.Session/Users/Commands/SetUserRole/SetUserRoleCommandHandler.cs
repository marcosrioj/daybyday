using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users.Commands.SetUserRole;

// Makes a user an admin, or an admin a user. The role is read on every admin request, so it applies at once.
internal sealed class SetUserRoleCommandHandler(IDbContextFactory<SecurityDbContext> factory, IChangeLog log)
    : IRequestHandler<SetUserRoleCommand, bool>
{
    public async Task<bool> Handle(SetUserRoleCommand command, CancellationToken ct)
    {
        if (!UserRoles.Valid(command.Role))
        {
            throw new ApiErrorException("invalid_role", 422);
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (command.Role != UserRoles.Admin)
        {
            await AdminSeats.Release(db, command.Id, ct);
        }
        var user = await db.Users.Where(row => row.Id == command.Id).SingleOrDefaultAsync(ct)
            ?? throw new ApiErrorException("user_missing", 404);
        var before = user.Role;
        user.Role = command.Role;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (before != command.Role)
        {
            await log.Record(
                "user_role",
                $"user={command.Id:D}",
                new FieldChange("role", before, command.Role)
            );
        }
        return true;
    }
}
