using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Automation.Business.Routine.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Tools.Migration.Runners;

namespace DayByDay.Api.Host;

internal static class Program
{
    public static async Task Main(string[] args)
    {
        var machine = new Machine(Environment.GetEnvironmentVariable("DAY_CONFIG") ?? "/run/day");
        await using var db = LocalDatabase.Create();
        if (args.Length != 0)
        {
            try
            {
                if (args is not ["--migrate"])
                {
                    throw new ArgumentException("Unsupported command");
                }

                await DatabaseMigrationRunner.Update(db);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine($"Offline operation failed ({error.GetType().Name}).");
                Environment.ExitCode = 1;
            }
            return;
        }

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(McpIngress.Configure(builder));
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 65536;
        });
        builder.Services.AddSingleton(machine).AddSingleton(db).AddFeatures().AddWebServices();

        var app = builder.Build();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var routines = scope.ServiceProvider.GetRequiredService<IRoutineNotificationService>();
            await routines.InitializeDefaults(app.Lifetime.ApplicationStopping);
        }

        app.Use(McpIngress.RouteConnector);
        app.UseRouting();
        app.UseMiddleware<ApiErrorHandlingMiddleware>();
        app.UseRateLimiter();
        app.UseMiddleware<LocalAccessMiddleware>();
        app.UseMiddleware<DatabaseAccessMiddleware>();
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapControllers();
        app.MapOpenApi("/api/openapi/{documentName}.json");
        app.MapMcp(McpAccess.Path);
        await app.RunAsync();
    }
}
