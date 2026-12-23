using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Extensions;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Service;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

// Settings pass through the Mail feature, as a restore applies them. No provider is called.
public sealed class BackupSettingsTests : IDisposable
{
    private static readonly Guid User = Guid.NewGuid();
    private readonly MemoryDocuments documents = new();
    private readonly GmailFake gmail = new();
    private readonly ServiceProvider services;
    private readonly BackupConfiguration configuration;

    private static readonly BackupSettings Saved = new(
        new BackupMailSettings(true, "sample-list", "America/Toronto"),
        new BackupAssistantSettings("Answer in French.\nKeep health out.", 7)
    );

    public BackupSettingsTests()
    {
        var planner = new PlannerFake();
        services = new ServiceCollection()
            .AddSessionBusiness()
            .AddMessageBusiness()
            .AddSingleton<IUserDocuments>(documents)
            .AddSingleton(new MailStore(documents, User))
            .AddSingleton(new PushSettings().At(null))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IHttpClientFactory>(gmail)
            .AddSingleton<IMailCredentials>(new MailCredentials())
            .AddSingleton<ITasksService>(planner)
            .AddSingleton<ICalendarService>(planner)
            .AddSingleton<IActivityService>(new ActivityFake())
            .AddSingleton<IChangeLog>(new ChangeLogFake())
            .AddSingleton<DayByDay.Assistant.Business.OpenAi.Abstractions.IOpenAiService>(new OpenAiFake())
            .AddSingleton<ICurrentUser>(new TestUser(User))
            .AddScoped<IMcpAccessService, McpAccessService>()
            .AddScoped<BackupConfiguration>()
            .BuildServiceProvider();
        configuration = services.CreateScope().ServiceProvider.GetRequiredService<BackupConfiguration>();
    }

    public void Dispose() => services.Dispose();

    [Fact]
    public async Task RestoredSettingsReplaceTheMailChoicesAndTheRulesForAssistants()
    {
        var before = await configuration.Capture(default);
        Assert.False(before.Mail.TriageEnabled);
        Assert.Equal(new BackupAssistantSettings("", 30), before.Assistants);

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

        await configuration.Apply(Saved with { Assistants = null }, current, default);
        Assert.Equal(1, documents.Count);
        await configuration.Apply(Saved, current, default);
        Assert.Equal(Saved, await configuration.Capture(default));
        Assert.Equal(2, documents.Count);
    }

    // An archive from before the rules for assistants says nothing about them, so a restore leaves them alone.
    [Fact]
    public async Task AnArchiveWithoutTheRulesForAssistantsKeepsTheCurrentOnes()
    {
        var before = await configuration.Capture(default);
        await configuration.Apply(Saved, before, default);
        var older = before with { Assistants = null };
        await configuration.Apply(older, Saved, default);
        Assert.Equal(before with { Assistants = Saved.Assistants }, await configuration.Capture(default));
        Assert.True(await configuration.TryRevert(Saved, older));
        Assert.Equal(Saved, await configuration.Capture(default));
    }

    [Fact]
    public async Task RulesThatCannotBeWrittenAreRefusedAndTheMailChoicesGoBack()
    {
        var current = await configuration.Capture(default);
        var target = Saved with { Assistants = Saved.Assistants! with { AskDays = 8 } };
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            configuration.Apply(target, current, default)
        );
        Assert.Equal("invalid_interval", error.Message);
        Assert.True(await configuration.TryRevert(current, target));
        Assert.Equal(current, await configuration.Capture(default));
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
    public async Task ADamagedMailDocumentCannotBeBackedUpAsDefaults()
    {
        documents.Write(User, "mail", "{");
        var failure = await Assert.ThrowsAsync<ApiErrorException>(() => configuration.Capture(default));
        Assert.Equal((503, "mail_unavailable"), (failure.Status, failure.Message));
        var (settings, error) = await configuration.TryCapture(default);
        Assert.Null(settings);
        Assert.Equal("mail_unavailable", error?.Message);
        Assert.Equal("{", documents.Read(User, "mail"));
    }

    [Fact]
    public async Task AFailedMailRollbackReportsIncompleteRecovery()
    {
        var before = await configuration.Capture(default);
        await configuration.Apply(Saved, before, default);
        documents.Write(User, "mail", "{");
        Assert.False(await configuration.TryRevert(before, Saved));
        Assert.Equal("{", documents.Read(User, "mail"));
    }
}
