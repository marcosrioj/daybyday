using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Api.Host.Middleware;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class OpenApiTests
{
    [Fact]
    public async Task SessionAndPlanningContractsArePublishedWithoutAProviderOrDatabase()
    {
        // Resolve the same MVC application parts as production, without starting a listener.
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                ApplicationName = typeof(LocalAccessMiddleware).Assembly.GetName().Name,
                EnvironmentName = "Testing",
            }
        );
        builder.Logging.ClearProviders();
        builder
            .Services.AddSingleton(
                new Machine(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")))
            )
            .AddSingleton(new McpIngress(null))
            .AddFeatures()
            .AddWebServices();
        await using var app = builder.Build();
        app.MapControllers();
        await using var scope = app.Services.CreateAsyncScope();
        var provider = scope.ServiceProvider.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        var document = await provider.GetOpenApiDocumentAsync(default);
        Assert.Contains("/api/session", document.Paths.Keys);
        Assert.Contains("/api/session/google", document.Paths.Keys);
        Assert.Contains(SessionCookies.Callback, document.Paths.Keys);
        Assert.DoesNotContain("/api/session/logout", document.Paths.Keys);
        Assert.DoesNotContain(document.Paths.Keys, path =>
            path.StartsWith("/api/automation", StringComparison.Ordinal)
        );
        Assert.Contains("/api/activity", document.Paths.Keys);
        Assert.Contains("/api/backups", document.Paths.Keys);
        Assert.Contains("/api/backups/upload", document.Paths.Keys);
        Assert.Contains("/api/backups/{id}/download", document.Paths.Keys);
        Assert.Contains("/api/backups/{id}/restore", document.Paths.Keys);
        Assert.Contains("/api/questions", document.Paths.Keys);
        Assert.Contains("/api/questions/{id}", document.Paths.Keys);
        Assert.Contains("/api/questions/tags", document.Paths.Keys);
        Assert.Contains("/api/questions/tags/{id}", document.Paths.Keys);
        Assert.Contains("/api/planning/google-tasks", document.Paths.Keys);
        Assert.Contains("/api/planning/google-tasks/{id}/complete-day", document.Paths.Keys);
        Assert.Contains("/api/planning/calendar", document.Paths.Keys);
        Assert.DoesNotContain("/api/session/unlock", document.Paths.Keys);
        Assert.DoesNotContain("/api/session/setup", document.Paths.Keys);
        Assert.DoesNotContain("/api/planning/google/connect", document.Paths.Keys);
        if (Environment.GetEnvironmentVariable("DAY_EXPORT_SCHEMA") is { Length: > 0 } output)
        {
            document.Servers = [new OpenApiServer { Url = "https://localhost:7443" }];
            var json = await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_2);
            await File.WriteAllTextAsync(output, json + Environment.NewLine);
        }
    }
}
