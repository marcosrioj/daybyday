using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Admin.Commands.SetVariable;

// Saves one value. The value is checked against the variable's kind and range, so the page cannot save a limit or an
// address that the app would ignore. Saving the value the environment or the default already supplies still stores it,
// so a later change to the environment does not move the setting.
internal sealed class SetVariableCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    DatabaseVariables variables,
    ICurrentUser user,
    IChangeLog log,
    TimeProvider clock
) : IRequestHandler<SetVariableCommand, bool>
{
    public async Task<bool> Handle(SetVariableCommand command, CancellationToken ct)
    {
        var definition = Variables.Find(command.Name) ?? throw new ApiErrorException("variable_missing", 404);
        var value = definition.Normalize(command.Value)
            ?? throw new ApiErrorException("variable_invalid", 422);
        var before = variables.Get(definition.Name);
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();
        var row = await db.Variables.SingleOrDefaultAsync(item => item.Name == definition.Name, ct);
        if (row == null)
        {
            db.Variables.Add(
                new VariableEntry
                {
                    Name = definition.Name,
                    Value = value,
                    UpdatedUtc = now,
                    UpdatedBy = user.UserId,
                }
            );
        }
        else
        {
            row.Value = value;
            row.UpdatedUtc = now;
            row.UpdatedBy = user.UserId;
        }
        await db.SaveChangesAsync(ct);
        variables.Invalidate();
        await log.Record(
            "variable_set",
            $"variable={definition.Name}",
            new FieldChange("value", before, value)
        );
        return true;
    }
}
