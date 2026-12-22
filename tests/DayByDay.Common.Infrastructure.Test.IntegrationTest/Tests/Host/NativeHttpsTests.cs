using System.Text.RegularExpressions;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Users.Abstractions;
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
        // Every setting is an environment variable. The host has no private folder.
        Assert.Equal(GoogleConnectionTests.Email, Environment.GetEnvironmentVariable("DAY_OWNER_EMAIL"));
        Assert.Equal(
            GoogleConnectionTests.Client,
            Environment.GetEnvironmentVariable("DAY_GOOGLE_CLIENT_ID")
        );
        Assert.False(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DAY_VAULT_KEY")));
        Assert.StartsWith("-----BEGIN", Environment.GetEnvironmentVariable("DAY_TLS_CERT"));
        Assert.StartsWith("-----BEGIN", Environment.GetEnvironmentVariable("DAY_TLS_KEY"));
        foreach (var retired in new[] { "DAY_CONFIG", "DAY_GOOGLE_DIR", "DAY_MCP_DIR", "DAY_OPENAI_DIR" })
        {
            Assert.Null(Environment.GetEnvironmentVariable(retired));
        }
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                ApplicationName = typeof(HostProgram).Assembly.GetName().Name,
                ContentRootPath = root,
            }
        );
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("https://127.0.0.1:17443");
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxRequestBodySize = 65536;
            options.ConfigureHttpsDefaults(https =>
                https.ServerCertificate = TlsCertificate.FromEnvironment()
            );
        });
        await using var db = LocalDatabase.Create();
        builder
            .Services.AddSingleton(db)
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

    private sealed class FixtureConnection(
        GoogleClients clients,
        IUserDirectory users,
        IGoogleGrantVault vault
    ) : IGoogleConnection, IDisposable
    {
        private readonly GoogleConnectionTests.Provider provider = new();
        private GoogleConnection Connection =>
            field ??= new GoogleConnection(
                clients,
                TimeProvider.System,
                new HttpClient(provider),
                users,
                vault
            );

        public SessionDto Status(string csrf, bool authenticated) => Connection.Status(csrf, authenticated);

        public void CancelPending() => Connection.CancelPending();

        public string Begin(
            GoogleConnectRequestDto request,
            string browser,
            string origin,
            GooglePurpose purpose,
            string? returnTo,
            Guid? userId = null
        )
        {
            var url = Connection.Begin(request, browser, origin, purpose, returnTo, userId);
            provider.Record(url, origin, request.TaskOccurrences, purpose == GooglePurpose.Login);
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
