using System.Text.Json.Nodes;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Api.Host.Middleware;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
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
            .Services.AddSingleton(new McpIngress(null))
            .AddSingleton<IObjectStore>(new MemoryObjectStore())
            .AddFeatures()
            .AddWebServices();
        await using var app = builder.Build();
        app.MapControllers();
        await using var scope = app.Services.CreateAsyncScope();
        var provider = scope.ServiceProvider.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        var document = await provider.GetOpenApiDocumentAsync(default);
        Assert.Contains("/api/session", document.Paths.Keys);
        Assert.Contains("/api/session/{provider}/callback", document.Paths.Keys);
        Assert.Contains("/api/integrations", document.Paths.Keys);
        Assert.Contains("/api/integrations/{provider}", document.Paths.Keys);
        Assert.Contains("/api/integrations/{provider}/connect", document.Paths.Keys);
        Assert.Contains("/api/users/{id}/role", document.Paths.Keys);
        Assert.Contains("/api/session/login", document.Paths.Keys);
        Assert.Contains("/api/session/logout", document.Paths.Keys);
        Assert.Contains("/api/activity", document.Paths.Keys);
        Assert.Contains("/api/backups", document.Paths.Keys);
        Assert.Contains("/api/backups/upload", document.Paths.Keys);
        Assert.Contains("/api/backups/{id}/download", document.Paths.Keys);
        Assert.Contains("/api/backups/{id}/restore", document.Paths.Keys);
        Assert.Contains("/api/questions", document.Paths.Keys);
        Assert.Contains("/api/questions/{id}", document.Paths.Keys);
        Assert.Contains("/api/questions/tags", document.Paths.Keys);
        Assert.Contains("/api/questions/tags/{id}", document.Paths.Keys);
        Assert.Contains("/api/planning/tasks", document.Paths.Keys);
        Assert.Contains("/api/planning/calendar", document.Paths.Keys);
        Assert.Contains("/api/openai", document.Paths.Keys);
        document.Servers = [new OpenApiServer { Url = "https://localhost:7443" }];
        var json = await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_2);
        var schema = JsonNode.Parse(json)!;
        var paths = schema["paths"]!;
        foreach (var resource in new[] { "tasks", "calendar" })
        {
            var parameters = paths["/api/planning/" + resource + "/{id}"]!["delete"]![
                "parameters"
            ]!.AsArray();
            Assert.Contains(parameters, p => p!["name"]!.GetValue<string>() == "If-Match");
            if (resource == "tasks")
            {
                Assert.Contains(parameters, p => p!["name"]!.GetValue<string>() == "listId");
            }
            Assert.All(parameters, p => Assert.True(p!["required"]!.GetValue<bool>()));
        }
        foreach (var name in new[] { "QuestionCreateRequestDto", "QuestionUpdateRequestDto" })
        {
            var question = schema["components"]!["schemas"]![name]!;
            Assert.NotNull(question["properties"]!["answer"]);
            Assert.DoesNotContain(question["required"]!.AsArray(), p => p!.GetValue<string>() == "answer");
        }
        Assert.NotNull(paths["/api/backups/{id}/restore"]!["post"]!["responses"]!["422"]);
        Assert.NotNull(paths["/api/mail/push"]!["post"]!["responses"]!["503"]);
        var notifications = paths["/api/messages/notifications"]!["get"]!;
        Assert.NotNull(notifications["responses"]!["503"]);
        Assert.NotNull(Assert.Single(notifications["security"]!.AsArray())!["Session"]);
        var markRead = paths["/api/messages/notifications/read"]!["put"]!;
        Assert.NotNull(markRead["responses"]!["422"]);
        var write = Assert.Single(markRead["security"]!.AsArray())!;
        Assert.NotNull(write["Session"]);
        Assert.NotNull(write["Csrf"]);
        Assert.NotNull(paths["/api/planning/tasks/{id}/completion"]!["put"]!["responses"]!["409"]);

        if (Environment.GetEnvironmentVariable("ENV_EXPORT_SCHEMA") is { Length: > 0 } output)
        {
            await File.WriteAllTextAsync(output, json + Environment.NewLine);
            return;
        }
        var contract = Path.Combine(ArchitectureTests.Root, "docs", "backend", "openapi.json");
        Assert.True(
            JsonNode.DeepEquals(schema, JsonNode.Parse(await File.ReadAllTextAsync(contract))),
            "The HTTP contract changed. Follow docs/frontend/README.md#update-the-api-contract."
        );
    }
}
