using System.Text.RegularExpressions;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using HostProgram = DayByDay.Api.Host.Program;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// tests/native.sh runs the production pipeline with a test-only Google HTTP transport.
// No test credential, environment override or bypass is added to the shipped host.
public sealed class NativeHttpsTests
{
    private sealed class NativeFactAttribute : FactAttribute
    {
        public NativeFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("DAY_NATIVE_FIXTURE") == null)
            {
                Skip = "Run through tests/native.sh with its disposable PostgreSQL instance.";
            }
        }
    }

    [NativeFact]
    public async Task DisposableHost()
    {
        var root = Environment.GetEnvironmentVariable("DAY_NATIVE_FIXTURE")!;
        Assert.Matches(new Regex(@"^/tmp/day-test[.][a-zA-Z0-9]{8}$"), root);
        Assert.True(File.Exists(Path.Combine(root, "data", "postmaster.pid")));
        Assert.Equal(root, Environment.GetEnvironmentVariable("PGHOST"));
        Assert.Equal(root + "/google", Environment.GetEnvironmentVariable("DAY_GOOGLE_DIR"));
        Assert.Equal(root + "/mcp", Environment.GetEnvironmentVariable("DAY_MCP_DIR"));
        Assert.Equal(root + "/openai", Environment.GetEnvironmentVariable("DAY_OPENAI_DIR"));
        var machine = new Machine(root + "/app");
        Assert.Equal(GoogleConnectionTests.Email, machine.Read("owner-email"));
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                ApplicationName = typeof(HostProgram).Assembly.GetName().Name,
                ContentRootPath = root,
            }
        );
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("https://127.0.0.1:17443");
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 65536);
        await using var db = LocalDatabase.Create();
        builder
            .Services.AddSingleton(machine)
            .AddSingleton(db)
            .AddSingleton(new McpIngress(null))
            .AddSingleton<IObjectStore>(new MemoryObjectStore())
            .AddFeatures()
            .AddWebServices()
            .AddSingleton<IGoogleConnection, FixtureConnection>();
        await using var app = builder.Build();
        HostProgram.ConfigurePipeline(app);
        await app.StartAsync();
        await File.WriteAllTextAsync(Path.Combine(root, "host.pid"), Environment.ProcessId.ToString());
        while (
            File.Exists(Path.Combine(root, "host.pid"))
            && File.Exists(Path.Combine(root, "data", "postmaster.pid"))
        )
        {
            await Task.Delay(200);
        }
        await app.StopAsync();
    }

    private sealed class FixtureConnection(GoogleGrantStore store) : IGoogleConnection, IDisposable
    {
        private readonly GoogleConnectionTests.Provider provider = new();
        private GoogleConnection Connection =>
            field ??= new GoogleConnection(store, TimeProvider.System, new HttpClient(provider));

        public SessionDto Status(string csrf, bool authenticated) => Connection.Status(csrf, authenticated);

        public bool Disconnect() => Connection.Disconnect();

        public string Begin(
            GoogleClientRequestDto client,
            string browser,
            string origin,
            GooglePurpose purpose,
            string? returnTo,
            Guid? userId = null
        )
        {
            var url = Connection.Begin(client, browser, origin, purpose, returnTo, userId);
            provider.Record(url, origin, login: purpose == GooglePurpose.Login);
            return url;
        }

        public Task<string> Complete(
            string browser,
            string origin,
            string state,
            string code,
            CancellationToken ct
        ) => Connection.Complete(browser, origin, state, code, ct);

        public Task<GoogleCompletion> CompleteSignIn(
            string browser,
            string origin,
            string state,
            string code,
            CancellationToken ct
        ) => Connection.CompleteSignIn(browser, origin, state, code, ct);

        public void Dispose() => Connection.Dispose();
    }
}
