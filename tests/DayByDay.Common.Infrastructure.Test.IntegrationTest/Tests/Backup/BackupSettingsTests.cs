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
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

// Settings pass through the Mail feature, as a restore applies them. No provider is called.
public sealed class BackupSettingsTests : IDisposable
{
    private readonly MemoryDocuments documents = new();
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
        )
    );

    public BackupSettingsTests()
    {
        var planner = new PlannerFake();
        services = new ServiceCollection()
            .AddMessageBusiness()
            .AddSingleton<IUserDocuments>(documents)
            .AddSingleton(new MailStore(documents, OwnerUser.OwnerId))
            .AddSingleton(new MailEndpoint(null))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IHttpClientFactory>(gmail)
            .AddSingleton<IGoogleMailCredentials>(new MailCredentials())
            .AddSingleton<IGoogleTasksService>(planner)
            .AddSingleton<ICalendarService>(planner)
            .AddSingleton<IActivityService>(new ActivityFake())
            .AddSingleton<IChangeLog>(new ChangeLogFake())
            .AddSingleton<DayByDay.Assistant.Business.OpenAi.Abstractions.IOpenAiService>(new OpenAiFake())
            .AddScoped<BackupConfiguration>()
            .BuildServiceProvider();
        configuration = services.CreateScope().ServiceProvider.GetRequiredService<BackupConfiguration>();
    }

    public void Dispose() => services.Dispose();

    [Fact]
    public async Task RestoredSettingsReplaceTheMailChoices()
    {
        var before = await configuration.Capture(default);
        Assert.False(before.Mail.TriageEnabled);

        await configuration.Apply(Saved, before, default);
        Assert.Equal(Saved, await configuration.Capture(default));

        // Putting the earlier settings back is the same operation.
        await configuration.Apply(before, Saved, default);
        Assert.Equal(before, await configuration.Capture(default));
    }

    [Fact]
    public async Task UnchangedSettingsWriteNothing()
    {
        var current = await configuration.Capture(default);
        await configuration.Apply(current, current, default);
        Assert.Equal(0, documents.Count);

        await configuration.Apply(Saved, current, default);
        Assert.Equal(Saved, await configuration.Capture(default));
        Assert.Equal(1, documents.Count);
    }

    [Fact]
    public async Task InvalidSettingsAreRefusedByTheirFeature()
    {
        var current = await configuration.Capture(default);
        var zone = Saved with { Mail = Saved.Mail with { Zone = "Sample/Nowhere" } };
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            configuration.Apply(zone, current, default)
        );
        Assert.Equal("invalid_mail_settings", error.Message);
        Assert.Equal(0, documents.Count);
    }

    [Fact]
    public async Task LongestPubSubNamesAcceptedByMailSurviveBackupAndRestore()
    {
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

    [Fact]
    public async Task ADamagedMailDocumentCannotBeBackedUpAsDefaults()
    {
        documents.Write(OwnerUser.OwnerId, "gmail", "{");
        var failure = await Assert.ThrowsAsync<ApiErrorException>(() => configuration.Capture(default));
        Assert.Equal((503, "mail_unavailable"), (failure.Status, failure.Message));
        var (settings, error) = await configuration.TryCapture(default);
        Assert.Null(settings);
        Assert.Equal("mail_unavailable", error?.Message);
        Assert.Equal("{", documents.Read(OwnerUser.OwnerId, "gmail"));
    }

    [Fact]
    public async Task AFailedMailRollbackReportsIncompleteRecovery()
    {
        var before = await configuration.Capture(default);
        await configuration.Apply(Saved, before, default);
        documents.Write(OwnerUser.OwnerId, "gmail", "{");
        Assert.False(await configuration.TryRevert(before, Saved));
        Assert.Equal("{", documents.Read(OwnerUser.OwnerId, "gmail"));
    }
}
