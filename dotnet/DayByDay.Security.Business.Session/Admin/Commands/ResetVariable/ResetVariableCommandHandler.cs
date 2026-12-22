using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Admin.Commands.ResetVariable;

// Removes the saved value, so the environment variable of the same name, or else the built-in default, applies again.
internal sealed class ResetVariableCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    DatabaseVariables variables,
    IChangeLog log
) : IRequestHandler<ResetVariableCommand, bool>
{
    public async Task<bool> Handle(ResetVariableCommand command, CancellationToken ct)
    {
        var definition = Variables.Find(command.Name) ?? throw new ApiErrorException("variable_missing", 404);
        var before = variables.Get(definition.Name);
        await using var db = await factory.CreateDbContextAsync(ct);
        var removed = await db.Variables.Where(row => row.Name == definition.Name).ExecuteDeleteAsync(ct);
        variables.Invalidate();
        if (removed > 0)
        {
            await log.Record(
                "variable_reset",
                $"variable={definition.Name}",
                new FieldChange("value", before, variables.Get(definition.Name))
            );
        }
        return true;
    }
}
