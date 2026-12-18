using DayByDay.Automation;
using DayByDay.Host;
using DayByDay.Security;
using DayByDay.Planning;
using DayByDay.Operations;
using Microsoft.AspNetCore.Mvc;
using ModelContextProtocol.AspNetCore;
using Npgsql;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

var machine = new Machine(Environment.GetEnvironmentVariable("DAY_CONFIG") ?? "/run/day");
var settings = new NpgsqlConnectionStringBuilder
{
    Host = Environment.GetEnvironmentVariable("PGHOST") ?? "postgres",
    Port = int.Parse(Environment.GetEnvironmentVariable("PGPORT") ?? "5432"),
    Username = Environment.GetEnvironmentVariable("PGUSER") ?? "dayapp",
    Database = Environment.GetEnvironmentVariable("PGDATABASE") ?? "daybyday",
    Password = machine.Read("database"),
    Pooling = true,
    MaxPoolSize = 16,
    Timeout = 5,
    CommandTimeout = 15,
    IncludeErrorDetail = false,
    LogParameters = false,
    RequireAuth = "ScramSHA256"
};
await using var db = NpgsqlDataSource.Create(settings.ConnectionString);
if (args.Length != 0)
{
    try
    {
        await Maintenance.Run(args.Single(), db, machine);
    }
    catch (Exception e) { Console.Error.WriteLine($"Maintenance failed: {e.GetType().Name}"); Environment.ExitCode = 1; }
    return;
}

var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(options => { options.AddServerHeader = false; options.Limits.MaxRequestBodySize = 65536; });
var services = builder.Services;
services.AddSingleton(machine).AddSingleton(db).AddSingleton(TimeProvider.System).AddSingleton<Vault>().AddSingleton<Access>();
services.AddControllers().AddApplicationPart(typeof(TaskItemController).Assembly).AddApplicationPart(typeof(RoutineController).Assembly).AddApplicationPart(typeof(BackupController).Assembly)
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.MaxDepth = 12;
        o.JsonSerializerOptions.AllowDuplicateProperties = false;
        o.JsonSerializerOptions.UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow;
    })
    .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = _ => new BadRequestObjectResult(new { errorCode = "invalid_input", messageError = "invalid_input", data = new { } }));
services.AddTaskItemBusiness().AddRoutineBusiness();
services.AddScoped<BackupService>().AddMediatR(o => o.RegisterServicesFromAssembly(typeof(BackupService).Assembly));
services.AddOpenApi();
services.AddSignalR();
services.AddHostedService<Watchdog>();
services.AddHttpContextAccessor();
services.AddSingleton<WebAuthn>();
services.AddMcpServer().WithHttpTransport(o => o.SessionMode = HttpServerSessionMode.Stateless)
    .WithTools<Muse>().WithResources<Muse>();
services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Request.Path.StartsWithSegments("/api/mcp") ? "mcp" : "portal",
        name => new FixedWindowRateLimiterOptions { PermitLimit = name == "mcp" ? 60 : 600, Window = TimeSpan.FromMinutes(1) }));
});
var app = builder.Build();
app.UseWebSockets();
app.UseRouting();
app.UseMiddleware<Boundary>();
app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();
app.MapHub<Changes>("/hub");
app.MapOpenApi("/api/openapi/{documentName}.json");
app.MapMcp("/api/mcp");
await app.RunAsync();
