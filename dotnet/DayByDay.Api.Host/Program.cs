using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Host.Sync;
using DayByDay.Api.Mcp;
using DayByDay.Tools.Migration.Runners;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace DayByDay.Api.Host;

internal static class Program
{
    public static async Task Main(string[] args)
    {
        await using var db = LocalDatabase.Create();
        if (args.Length != 0)
        {
            try
            {
                switch (args)
                {
                    case ["--migrate"]:
                        await DatabaseMigrationRunner.Update(db);
                        break;
                    case ["--export-store"]:
                        // The tar goes to standard output. Only a count goes to standard error.
                        await using (var output = Console.OpenStandardOutput())
                        {
                            var exported = await StoreArchive.Export(
                                StoreArchive.FromEnvironment(),
                                output,
                                default
                            );
                            Console.Error.WriteLine($"Exported {exported} files.");
                        }
                        break;
                    case ["--import-store"]:
                        await using (var input = Console.OpenStandardInput())
                        {
                            var (stored, refused) = await StoreArchive.Import(
                                StoreArchive.FromEnvironment(),
                                input,
                                default
                            );
                            Console.Error.WriteLine($"Imported {stored} files, refused {refused}.");
                            Environment.ExitCode = refused > 0 ? 1 : 0;
                        }
                        break;
                    default:
                        throw new ArgumentException("Unsupported command");
                }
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
            ConfigureLimits(options);
            if (TlsCertificate.FromEnvironment() is { } certificate)
            {
                options.ConfigureHttpsDefaults(https => https.ServerCertificate = certificate);
            }
        });
        builder.Services.AddSingleton(db).AddFeatures().AddWebServices();
        SyncWorker.AddSync(builder.Services);
        MessageWorker.AddMessages(builder.Services);

        var app = builder.Build();

        ConfigurePipeline(app);
        await app.RunAsync();
    }

    // A request holds 64 KiB. A route that takes a long text, a batch or a file raises it with RequestSizeLimit.
    internal static void ConfigureLimits(KestrelServerOptions options)
    {
        options.AddServerHeader = false;
        options.Limits.MaxRequestBodySize = 65536;
    }

    internal static void ConfigurePipeline(WebApplication app)
    {
        app.Use(McpIngress.RouteConnector);
        app.UseRouting();
        app.UseMiddleware<ApiErrorHandlingMiddleware>();
        app.Use(LocalAccessMiddleware.SetSecurityHeaders);
        app.Use(ClientLimitsMiddleware.Apply);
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
                    || PublicPages.Contains(context.Request.Path)
                ),
            files => files.Use(PublicPages.Open).UseDefaultFiles().UseStaticFiles()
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
