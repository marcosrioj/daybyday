using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Operations.Business.Backup.Persistence;

namespace DayByDay.Api.Host.Middleware;

public sealed class DatabaseAccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, BackupGate gate)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api/backups"))
        {
            try
            {
                await next(context);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new ApiErrorException("backup_unavailable", 503);
            }
            return;
        }

        using var request = path.StartsWithSegments("/api") ? gate.EnterRequest() : null;
        await next(context);
    }
}
