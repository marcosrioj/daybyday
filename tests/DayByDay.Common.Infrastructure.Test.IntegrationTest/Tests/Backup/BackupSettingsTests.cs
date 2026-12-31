using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Settings;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

// The settings that a backup holds go through the features that own them: what the user chose for OpenAI through Messages,
// and the rules for assistants through the access of assistants. No provider is called.
[Collection("planning")]
public sealed class BackupSettingsTests(PlanningDatabase database)
{
    private static readonly BackupAssistantSettings Rules = new("Answer in French.\nKeep health out.", 7);

    // One scope that says nothing except what the test names.
    private static BackupMessageChoice Choice(
        string channel,
        string? address = null,
        bool? replies = null,
        bool? sorting = null,
        string? creation = null,
        string? list = null,
        string? zone = null,
        bool paused = false
    ) =>
        new(
            channel,
            address == null ? null : "google",
            address,
            paused,
            replies,
            null,
            null,
            null,
            null,
            sorting,
            creation,
            null,
            null,
            null,
            list,
            zone
        );

    private static readonly BackupMessageChoice ForMail = Choice(
        "email",
        sorting: true,
        creation: "review",
        list: "sample-list",
        zone: "America/Toronto"
    );
    private static readonly BackupMessageChoice ForMailbox = Choice(
        "email",
        MessageOwner.Address,
        replies: true,
        sorting: false,
        paused: true
    );

    // What the settings of a user are, and what a restore does with them.
    private sealed class Settings(MessageHarness app, MessageOwner owner)
    {
        public Task<BackupSettings> Capture() =>
            app.As<BackupConfiguration, BackupSettings>(owner.Id, item => item.Capture(default));

        public Task Apply(BackupSettings target, BackupSettings current) =>
            app.As<BackupConfiguration, bool>(owner.Id, async item =>
            {
                await item.Apply(target, current, default);
                return true;
            });

        public Task<bool> Revert(BackupSettings previous, BackupSettings attempted) =>
            app.As<BackupConfiguration, bool>(owner.Id, item => item.TryRevert(previous, attempted));

        public async Task<PreferenceEntry[]> Rows()
        {
            await using var db = app.Db(owner.Id);
            return await db.Preferences.OrderBy(row => row.CreatedUtc).ToArrayAsync();
        }
    }

    // Two settings are the same when they say the same, scope by scope.
    private static void Same(BackupSettings expected, BackupSettings actual)
    {
        Assert.Equal(expected.Mail, actual.Mail);
        Assert.Equal(expected.Assistants, actual.Assistants);
        Assert.Equal(expected.Messages, actual.Messages);
    }

    [PlanningFact]
    public async Task ARestoreReplacesTheChoicesAndTheRulesAndCanTakeThemBack()
    {
        await using var app = await MessageHarness.Start(database);
        var owner = app.User();
        await owner.Mailbox();
        var settings = new Settings(app, owner);
        var before = await settings.Capture();
        Same(new(null, new("", 30), []), before);

        var saved = new BackupSettings(
            null,
            Rules,
            [Choice("") with { UnlinkedKeepDays = 12 }, ForMail, ForMailbox]
        );
        await settings.Apply(saved, before);
        Same(saved, await settings.Capture());
        Assert.Equal(12, (await owner.Messages()).UnlinkedKeepDays);

        // A failure later in the restore puts everything back.
        Assert.True(await settings.Revert(before, saved));
        Same(before, await settings.Capture());
        Assert.Equal(7, (await owner.Messages()).UnlinkedKeepDays);

        // A backup without choices takes the general ones away. What it does not know of, such as a mailbox, stays.
        await settings.Apply(saved, before);
        await settings.Apply(before, saved);
        Same(new(null, before.Assistants, [ForMailbox]), await settings.Capture());
    }

    [PlanningFact]
    public async Task UnchangedSettingsWriteNothing()
    {
        await using var app = await MessageHarness.Start(database);
        var owner = app.User();
        var settings = new Settings(app, owner);
        var before = await settings.Capture();
        await settings.Apply(before, before);
        Assert.Empty(await settings.Rows());

        var saved = new BackupSettings(null, Rules, [ForMail]);
        await settings.Apply(saved, before);
        var row = Assert.Single(await settings.Rows());
        await settings.Apply(saved, await settings.Capture());
        Assert.Equal(row.Version, Assert.Single(await settings.Rows()).Version);
    }

    // An archive from before the rules for assistants says nothing about them, so a restore leaves them alone.
    [PlanningFact]
    public async Task AnArchiveWithoutTheRulesForAssistantsKeepsTheCurrentOnes()
    {
        await using var app = await MessageHarness.Start(database);
        var settings = new Settings(app, app.User());
        var before = await settings.Capture();
        var saved = new BackupSettings(null, Rules, [ForMail]);
        await settings.Apply(saved, before);
        var older = before with { Assistants = null };
        await settings.Apply(older, saved);
        Same(before with { Assistants = Rules }, await settings.Capture());
        Assert.True(await settings.Revert(saved, older));
        Same(saved, await settings.Capture());
    }

    [PlanningFact]
    public async Task RulesThatCannotBeWrittenAreRefusedAndTheChoicesGoBack()
    {
        await using var app = await MessageHarness.Start(database);
        var settings = new Settings(app, app.User());
        var before = await settings.Capture();
        var target = new BackupSettings(null, Rules with { AskDays = 8 }, [ForMail]);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => settings.Apply(target, before));
        Assert.Equal("invalid_interval", error.Message);
        Assert.True(await settings.Revert(before, target));
        Same(before, await settings.Capture());
    }

    [PlanningFact]
    public async Task AChoiceThatIsNotPossibleIsRefusedAndNothingIsWritten()
    {
        await using var app = await MessageHarness.Start(database);
        var settings = new Settings(app, app.User());
        var before = await settings.Capture();
        foreach (
            var (choice, field) in new[]
            {
                (ForMail with { Zone = "Sample/Nowhere" }, "zone"),
                (ForMail with { Creation = "always" }, "creation"),
                (ForMail with { TaskListId = new string('t', 513) }, "taskListId"),
                (ForMail with { Channel = "fax" }, "channel"),
                (ForMail with { Provider = "google" }, "address"),
                (ForMailbox with { Channel = "sms" }, "address"),
            }
        )
        {
            var target = new BackupSettings(null, before.Assistants, [Choice("sms", sorting: true), choice]);
            var error = await Assert.ThrowsAsync<ApiErrorException>(() => settings.Apply(target, before));
            Assert.Equal(("invalid_message", field), (error.Message, error.Details!["field"]));
            Assert.Empty(await settings.Rows());
        }
    }

    [PlanningFact]
    public async Task AFailedRollbackReportsIncompleteRecoveryAndPutsBackTheRest()
    {
        await using var app = await MessageHarness.Start(database);
        var settings = new Settings(app, app.User());
        var before = await settings.Capture();
        var saved = new BackupSettings(null, Rules, [ForMail]);
        await settings.Apply(saved, before);

        var broken = before with { Messages = [ForMail with { Zone = "Sample/Nowhere" }] };
        Assert.False(await settings.Revert(broken, saved));
        Same(saved with { Assistants = before.Assistants }, await settings.Capture());
    }

    // Before text messages and email had one place, one choice covered the mail of a user: whether new mail became tasks and
    // events. It counts for the channel and for every mailbox that has its own choices. Whatever else OpenAI does with an
    // email stays as the user has it.
    [PlanningTheory]
    [InlineData(true, "automatic")]
    [InlineData(false, "off")]
    public async Task AnOlderArchiveSpeaksForEveryMailbox(bool triage, string creation)
    {
        await using var app = await MessageHarness.Start(database);
        var owner = app.User();
        await owner.Mailbox();
        var settings = new Settings(app, owner);
        await settings.Apply(
            new(null, Rules, [Choice("", replies: true), ForMailbox]),
            await settings.Capture()
        );
        var older = new BackupSettings(
            new BackupMailSettings(triage, "older-list", "America/Vancouver"),
            Rules
        );
        await settings.Apply(older, await settings.Capture());

        var sorting = Choice(
            "email",
            sorting: triage,
            creation: creation,
            list: "older-list",
            zone: "America/Vancouver"
        );
        Same(
            new(
                null,
                Rules,
                [
                    Choice("", replies: true),
                    sorting,
                    sorting with
                    {
                        Provider = "google",
                        Address = MessageOwner.Address,
                        Paused = true,
                        Replies = true,
                    },
                ]
            ),
            await settings.Capture()
        );
        // The same archive again changes nothing.
        var versions = (await settings.Rows()).Select(row => row.Version).ToArray();
        await settings.Apply(older, await settings.Capture());
        Assert.Equal(versions, (await settings.Rows()).Select(row => row.Version));
    }

    // A backup brings choices and never the agreement that OpenAI reads an account. One that the user gave to the present
    // words stays, and one from before does not cover what the backup turns on.
    [PlanningFact]
    public async Task ARestoreNeverLetsOpenAiReadAnAccount()
    {
        await using var app = await MessageHarness.Start(database);
        var owner = app.User();
        await owner.Mailbox();
        var settings = new Settings(app, owner);
        var saved = new BackupSettings(
            null,
            new("", 30),
            [Choice("email", MessageOwner.Address, replies: true, sorting: true, creation: "automatic")]
        );
        await settings.Apply(saved, await settings.Capture());
        var row = Assert.Single(await settings.Rows());
        Assert.Null(row.AllowedUtc);
        var scope = await owner.Ai(MessageChannels.Email);
        Assert.Equal(
            ("on", "permission", "not_allowed"),
            (
                scope.Of(MessageOperations.Sorting).Value,
                scope.Of(MessageOperations.Sorting).State,
                scope.Of(MessageOperations.Sorting).Reason
            )
        );

        // The user agrees, turns something off and restores the backup again.
        await owner.Allow(choices => choices with { Sorting = false }, MessageChannels.Email);
        await settings.Apply(saved, await settings.Capture());
        Assert.NotNull(Assert.Single(await settings.Rows()).AllowedUtc);
        Assert.Equal("enabled", (await owner.Ai(MessageChannels.Email)).Of(MessageOperations.Sorting).State);

        // An agreement to the words of an earlier version.
        await owner.Allow(choices => choices with { Sorting = false }, MessageChannels.Email);
        await using (var db = app.Db(owner.Id))
        {
            await db.Preferences.ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.AllowedNotice, MessageNotices.Former)
            );
        }
        await settings.Apply(saved, await settings.Capture());
        row = Assert.Single(await settings.Rows());
        Assert.Equal((null, null), (row.AllowedUtc, row.AllowedNotice));
    }

    // The number of a phone is not part of a backup, so what the user chose for that phone alone is not either.
    [PlanningFact]
    public async Task TheChoicesForOnePhoneStayHere()
    {
        await using var app = await MessageHarness.Start(database);
        var owner = await app.Owner("+16045550123");
        await owner.Reads();
        var settings = new Settings(app, owner);
        Assert.Empty((await settings.Capture()).Messages!);
        await owner.Allow(choices => choices with { Sorting = true }, account: false);
        var kept = Assert.Single((await settings.Capture()).Messages!);
        Assert.Equal(Choice("sms", sorting: true), kept);
        // And a restore leaves them as they are.
        await settings.Apply(new(null, new("", 30), []), await settings.Capture());
        Assert.Equal("enabled", (await owner.Ai(MessageChannels.Sms)).Of(MessageOperations.Replies).State);
        Assert.Empty((await settings.Capture()).Messages!);
    }

    // Everybody has settings of their own.
    [PlanningFact]
    public async Task ARestoreOfOneUserLeavesTheOthersAlone()
    {
        await using var app = await MessageHarness.Start(database);
        var (ana, sam) = (app.User(), app.User());
        var (hers, theirs) = (new Settings(app, ana), new Settings(app, sam));
        var saved = new BackupSettings(null, Rules, [ForMail]);
        await hers.Apply(saved, await hers.Capture());
        Same(new(null, new("", 30), []), await theirs.Capture());
        await theirs.Apply(new(null, new("", 30), []), await theirs.Capture());
        Same(saved, await hers.Capture());
    }
}
