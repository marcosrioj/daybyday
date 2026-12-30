using System.Text.RegularExpressions;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Api.Host.Google;
using DayByDay.Api.Host.Sync;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
            if (Environment.GetEnvironmentVariable("ENV_NATIVE_FIXTURE") == null)
            {
                Skip = "Run through tests/native.sh with its disposable PostgreSQL instance.";
            }
        }
    }

    [NativeFact]
    public async Task DisposableHost()
    {
        var root = Environment.GetEnvironmentVariable("ENV_NATIVE_FIXTURE")!;
        Assert.Matches(new Regex(@"^/tmp/day-test[.][a-zA-Z0-9]{8}$"), root);
        Assert.True(File.Exists(Path.Combine(root, "data", "postmaster.pid")));
        Assert.Equal(root, Environment.GetEnvironmentVariable("PGHOST"));
        // Every setting is an environment variable. The host has no private folder.
        Assert.Equal(GoogleFixture.Client, Environment.GetEnvironmentVariable("ENV_GOOGLE_CLIENT_ID"));
        Assert.False(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ENV_VAULT_KEY")));
        Assert.StartsWith("-----BEGIN", Environment.GetEnvironmentVariable("ENV_TLS_CERT"));
        Assert.StartsWith("-----BEGIN", Environment.GetEnvironmentVariable("ENV_TLS_KEY"));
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
            HostProgram.ConfigureLimits(options);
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
            .RemoveAll<IAccountProvider>()
            .AddSingleton<IAccountProvider>(new RecordedGoogle());
        // The worker of text messages runs with the restricted database role, as it does in an installation.
        MessageWorker.AddMessages(builder.Services);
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

    // The host's own Google provider over the fixture. Each consent address is recorded, so the shell script can finish
    // it with the state as the code.
    private sealed class RecordedGoogle : IAccountProvider
    {
        private readonly GoogleFixture fixture = new();
        private readonly GoogleAccount google;

        public RecordedGoogle() => google = fixture.Account();

        public string Id => google.Id;
        public string Name => google.Name;
        public bool Configured => google.Configured;
        public bool SignIn => google.SignIn;
        public string[] Capabilities => google.Capabilities;

        public string Authorize(ConsentAttempt attempt)
        {
            var url = google.Authorize(attempt);
            var origin = new Uri(attempt.Callback).GetLeftPart(UriPartial.Authority);
            fixture.Record(url, origin, attempt.Purpose == ConsentPurpose.SignIn);
            return url;
        }

        public Task<ProviderAccount> Exchange(ConsentAttempt attempt, string code, CancellationToken ct) =>
            google.Exchange(attempt, code, ct);

        public Task<ProviderToken?> Refresh(IntegrationGrant grant, CancellationToken ct) =>
            google.Refresh(grant, ct);
    }
}
