using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Host.Sync;
using DayByDay.Api.Mcp;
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
        SyncWorker.AddSync(builder.Services, builder.Configuration);

        var app = builder.Build();

        ConfigurePipeline(app);
        await app.RunAsync();
    }

    internal static void ConfigurePipeline(WebApplication app)
    {
        app.Use(McpIngress.RouteConnector);
        app.UseRouting();
        app.UseMiddleware<ApiErrorHandlingMiddleware>();
        app.Use(LocalAccessMiddleware.SetSecurityHeaders);
        app.Use(OAuthLimitsMiddleware.Apply);
        app.UseRateLimiter();
        app.UseMiddleware<LocalAccessMiddleware>();
        app.UseWhen(
            context =>
                context.GetEndpoint() == null
                && (
                    context.Request.Path.Value
                        is "/"
                            or "/index.html"
                            or "/theme.js"
                            or "/day.svg"
                            or "/notification-worker.js"
                    || context.Request.Path.StartsWithSegments("/assets")
                ),
            files => files.UseDefaultFiles().UseStaticFiles()
        );
        app.UseAuthentication();
        app.UseAuthorization();
        app.Use(LocalAccessMiddleware.CheckBrowserWrite);
        app.UseMiddleware<DatabaseAccessMiddleware>();
        app.MapControllers();
        app.MapOpenApi("/api/openapi/{documentName}.json");
        app.MapMcp(McpAccess.Path);
    }
}
