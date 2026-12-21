using System.Text.Json;
using DayByDay.Assistant.Business.OpenAi.Extensions;
using DayByDay.Assistant.Business.OpenAi.Storage;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Extensions;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

// Settings pass through the Mail and Assistant features, as a restore applies them. No provider is called.
public sealed class BackupSettingsTests : IDisposable
{
    private const string Key = "sk-proj-SYNTHETIC0000000000000000000wxyz";
    private readonly string google = Directory.CreateTempSubdirectory().FullName;
    private readonly string openAi = Directory.CreateTempSubdirectory().FullName;
    private readonly GmailFake gmail = new();
    private readonly ServiceProvider services;
    private readonly BackupConfiguration configuration;

    private static readonly BackupSettings Saved = new(
        new BackupMailSettings(
            "projects/sample-project/topics/daybyday-mail",
            "projects/sample-project/subscriptions/daybyday-mail",
            "daybyday-push@sample-project.iam.gserviceaccount.com",
            true,
            "sample-list",
            "America/Toronto"
        ),
        new BackupOpenAiSettings("platform", "sample-plan-model", "low", "sample-api-model", null)
    );

    public BackupSettingsTests()
    {
        var planner = new PlannerFake();
        services = new ServiceCollection()
            .AddOpenAiBusiness()
            .AddMessageBusiness()
            .AddSingleton(new OpenAiFiles(openAi))
            .AddSingleton(new MailStore(google))
            .AddSingleton(new MailEndpoint(null))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IHttpClientFactory>(gmail)
            .AddSingleton<IGoogleMailCredentials>(new MailCredentials())
            .AddSingleton<IGoogleTasksService>(planner)
            .AddSingleton<ICalendarService>(planner)
            .AddSingleton<IActivityService>(new ActivityFake())
            .AddSingleton<IChangeLog>(new ChangeLogFake())
            .AddScoped<BackupConfiguration>()
            .BuildServiceProvider();
        configuration = services.CreateScope().ServiceProvider.GetRequiredService<BackupConfiguration>();
    }

    public void Dispose()
    {
        services.Dispose();
        Directory.Delete(google, true);
        Directory.Delete(openAi, true);
    }

    [Fact]
    public async Task RestoredSettingsReplaceChoicesButKeepEverySecret()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var store = new PrivateFile(openAi);
        store.Write(
            "chatgpt.json",
            new Dictionary<string, object?>
            {
                ["HostId"] = Guid.NewGuid(),
                ["Subject"] = "sample-subject",
                ["AccessToken"] = "fixture-access",
                ["RefreshToken"] = "fixture-refresh",
                ["Model"] = "earlier-model",
                ["Effort"] = "high",
            }
        );
        store.Write("platform.json", new Dictionary<string, object?> { ["Key"] = Key });

        var before = await configuration.Capture(default);
        Assert.Equal("chatgpt", before.OpenAi.Provider);
        Assert.Equal(("earlier-model", "high"), (before.OpenAi.ChatGptModel, before.OpenAi.ChatGptEffort));
        Assert.False(before.Mail.TriageEnabled);

        await configuration.Apply(Saved, before, default);
        Assert.Equal(Saved, await configuration.Capture(default));

        var plan = Read("chatgpt.json");
        Assert.Equal("fixture-access", plan.GetProperty("AccessToken").GetString());
        Assert.Equal("fixture-refresh", plan.GetProperty("RefreshToken").GetString());
        Assert.Equal("sample-subject", plan.GetProperty("Subject").GetString());
        Assert.Equal(Key, Read("platform.json").GetProperty("Key").GetString());
        Assert.Equal("platform", Read("openai.json").GetProperty("Provider").GetString());

        // Putting the earlier settings back is the same operation.
        await configuration.Apply(before, Saved, default);
        Assert.Equal(before, await configuration.Capture(default));
        Assert.Equal("fixture-access", Read("chatgpt.json").GetProperty("AccessToken").GetString());
    }

    [Fact]
    public async Task UnchangedSettingsWriteNothingAndAFreshInstallKeepsTheModelForSignIn()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var current = await configuration.Capture(default);
        await configuration.Apply(current, current, default);
        Assert.Empty(Directory.GetFiles(openAi));
        Assert.Empty(Directory.GetFiles(google));

        await configuration.Apply(Saved, current, default);
        Assert.Equal(Saved, await configuration.Capture(default));
        var plan = Read("chatgpt.json");
        Assert.NotEqual(Guid.Empty, plan.GetProperty("HostId").GetGuid());
        Assert.Equal(JsonValueKind.Null, plan.GetProperty("AccessToken").ValueKind);
        Assert.Equal(JsonValueKind.Null, Read("platform.json").GetProperty("Key").ValueKind);
    }

    [Fact]
    public async Task InvalidSettingsAreRefusedByTheirFeature()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var current = await configuration.Capture(default);
        var zone = Saved with { Mail = Saved.Mail with { Zone = "Sample/Nowhere" } };
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            configuration.Apply(zone, current, default)
        );
        Assert.Equal("invalid_mail_settings", error.Message);
        var model = Saved with { OpenAi = Saved.OpenAi with { PlatformModel = "bad model" } };
        error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            configuration.Apply(
                model,
                current with
                {
                    OpenAi = model.OpenAi with { Provider = "chatgpt" },
                },
                default
            )
        );
        Assert.Equal("openai_model_invalid", error.Message);
        Assert.False(File.Exists(Path.Combine(openAi, "openai.json")));
    }

    [Fact]
    public async Task LongestPubSubNamesAcceptedByMailSurviveBackupAndRestore()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var project = new string('p', 30);
        var resource = new string('r', 255);
        var settings = Saved with
        {
            Mail = Saved.Mail with
            {
                Topic = $"projects/{project}/topics/{resource}",
                Subscription = $"projects/{project}/subscriptions/{resource}",
            },
        };
        var before = await configuration.Capture(default);
        await configuration.Apply(settings, before, default);
        var snapshot = new BackupSnapshot(
            DateTimeOffset.UnixEpoch,
            [],
            [],
            [],
            [],
            await configuration.Capture(default)
        );
        var copy = BackupArchive.Decode(BackupArchive.Encode(snapshot));
        Assert.Equal(settings, copy.Settings);
        await configuration.Apply(before, settings, default);
        await configuration.Apply(copy.Settings!, before, default);
        Assert.Equal(settings, await configuration.Capture(default));
    }

    [Theory]
    [InlineData("gmail.json", "{", "mail_unavailable")]
    [InlineData("chatgpt.json", "{", "openai_storage_unavailable")]
    [InlineData("platform.json", "{", "openai_storage_unavailable")]
    [InlineData("openai.json", "{", "openai_storage_unavailable")]
    [InlineData("openai.json", "{}", "openai_storage_unavailable")]
    [InlineData("openai.json", "{\"Provider\":\"unknown\"}", "openai_storage_unavailable")]
    public async Task DamagedSettingsCannotBeBackedUpAsDefaults(string name, string content, string code)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var damaged = Path.Combine(name == "gmail.json" ? google : openAi, name);
        await File.WriteAllTextAsync(damaged, content);
        File.SetUnixFileMode(damaged, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var failure = await Assert.ThrowsAsync<ApiErrorException>(() => configuration.Capture(default));
        Assert.Equal(503, failure.Status);
        Assert.Equal(code, failure.Message);
        var (settings, error) = await configuration.TryCapture(default);
        Assert.Null(settings);
        Assert.Equal(code, error?.Message);
        Assert.Equal(content, await File.ReadAllTextAsync(damaged));
    }

    [Fact]
    public async Task FailedOpenAiChoiceCanBeRevertedAfterMailWasWritten()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var before = await configuration.Capture(default);
        var invalid = Saved with { OpenAi = Saved.OpenAi with { PlatformModel = "bad model" } };
        var failure = await Assert.ThrowsAsync<ApiErrorException>(() =>
            configuration.Apply(invalid, before, default)
        );
        Assert.Equal("openai_model_invalid", failure.Message);
        Assert.Equal(Saved.Mail, (await configuration.Capture(default)).Mail);
        Assert.True(await configuration.TryRevert(before, invalid));
        Assert.Equal(before, await configuration.Capture(default));
    }

    [Fact]
    public async Task AFailedMailRollbackStillAttemptsOpenAiAndReportsIncompleteRecovery()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var before = await configuration.Capture(default);
        await configuration.Apply(Saved, before, default);
        var damaged = Path.Combine(google, "gmail.json");
        await File.WriteAllTextAsync(damaged, "{");
        Assert.False(await configuration.TryRevert(before, Saved));
        Assert.Equal("{", await File.ReadAllTextAsync(damaged));
        Assert.Equal(before.OpenAi.Provider, Read("openai.json").GetProperty("Provider").GetString());
        Assert.Equal(JsonValueKind.Null, Read("platform.json").GetProperty("Model").ValueKind);
    }

    private JsonElement Read(string name) => JsonElement.Parse(File.ReadAllText(Path.Combine(openAi, name)));
}
