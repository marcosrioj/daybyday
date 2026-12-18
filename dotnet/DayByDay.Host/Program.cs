using DayByDay.Host.Configuration;
using DayByDay.Host.Extensions;
using DayByDay.Host.Hubs;
using DayByDay.Host.Middleware;
using DayByDay.Security;
using DayByDay.Tools.Maintenance;

var machine = new Machine(Environment.GetEnvironmentVariable("DAY_CONFIG") ?? "/run/day");
await using var db = LocalDatabase.Create(machine);
if (args.Length != 0)
{
    try
    {
        await Maintenance.Run(args.Single(), db, machine);
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"Maintenance failed: {error.GetType().Name}");
        Environment.ExitCode = 1;
    }
    return;
}

var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 65536;
});
builder.Services.AddSingleton(machine).AddSingleton(db).AddFeatures().AddPortal();

var app = builder.Build();
app.UseWebSockets();
app.UseRouting();
app.UseMiddleware<ApiErrorHandlingMiddleware>();
app.UseMiddleware<LocalAccessMiddleware>();
app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();
app.MapHub<Changes>("/hub");
app.MapOpenApi("/api/openapi/{documentName}.json");
app.MapMcp("/api/mcp");
await app.RunAsync();
