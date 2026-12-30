using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Messages.Common.Persistence.Keys;
using DayByDay.Messages.Common.Persistence.Migrations;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Common.Persistence.Entities;
using DayByDay.Tools.Migration.Runners;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// Start with the actual released schema. The production runner must do all the work, including on an earlier export.
[Collection("planning")]
public sealed class MessagesUpgradeTests(PlanningDatabase database)
{
    private static readonly DateTimeOffset Then = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();
    private static readonly Guid Phone = Guid.NewGuid();
    private static readonly Guid Notice = Guid.NewGuid();
    private static readonly Guid Grant = Guid.NewGuid();
    private static readonly string LongList = new('L', 512);
    private const string Address = "first@example.test";

    private static async Task Earlier(NpgsqlDataSource owner)
    {
        await using var security = PlanningDatabase.SecurityContext(owner);
        await using var planning = PlanningDatabase.Context(owner);
        await using var memory = PlanningDatabase.MemoryContext(owner);
        await security.Database.MigrateAsync();
        await planning.Database.MigrateAsync();
        await memory.Database.MigrateAsync();
        await PlanningDatabase.MigrateFormerSms(owner);
        PlanningDatabase.AddUser(owner, First);
        PlanningDatabase.AddUser(owner, Second);
    }

    private static UserDocumentEntry Document(Guid user, string name, object value) =>
        new()
        {
            UserId = user,
            Name = name,
            Content = JsonSerializer.Serialize(value),
            UpdatedUtc = Then,
        };

    private static async Task Upgrade(NpgsqlDataSource owner)
    {
        await DatabaseMigrationRunner.Update(owner);
        await DatabaseMigrationRunner.Update(owner);
    }

    [PlanningFact]
    public async Task MailChoicesKeepTheListAndTheIncompleteWindowWithoutAllowingNewUses()
    {
        await using var isolated = await database.Isolated(async owner =>
        {
            await Earlier(owner);
            await using var security = PlanningDatabase.SecurityContext(owner);
            security.Integrations.Add(
                new()
                {
                    UserId = First,
                    Provider = "google",
                    Subject = "first",
                    Email = Address,
                    Payload = [1, 2],
                    CreatedUtc = Then,
                    UpdatedUtc = Then,
                }
            );
            security.UserDocuments.AddRange(
                Document(
                    First,
                    "mail",
                    new
                    {
                        TriageEnabled = true,
                        TaskListId = LongList,
                        Zone = "America/Toronto",
                        WatchProvider = "google",
                        WatchEmail = "FIRST@example.test",
                        Position = "101",
                        Resume = "110",
                        WatchExpiresUtc = Then.AddDays(5),
                        Handled = new[] { "a", "b", "a" },
                        LastSyncUtc = Then,
                        LastChecked = 7,
                        LastSkipped = 3,
                        LastIgnored = 1,
                        LastCreated = 2,
                        LastFailed = 1,
                        LastError = "mail_triage_failed",
                        Failures = new[]
                        {
                            new
                            {
                                MessageId = "b",
                                FailedUtc = Then,
                                Code = "mail_denied",
                            },
                        },
                    }
                ),
                Document(
                    First,
                    "notifications",
                    new[]
                    {
                        new
                        {
                            Id = Notice,
                            Kind = "task",
                            Title = "Private reminder",
                            RecordId = "t",
                            ListId = "list",
                            CreatedUtc = Then,
                            Read = true,
                        },
                    }
                ),
                Document(First, "untouched", new { Name = "sample" }),
                Document(
                    Second,
                    "mail",
                    new
                    {
                        TriageEnabled = false,
                        Zone = "UTC",
                        WatchProvider = "google",
                        WatchEmail = "second@example.test",
                        Position = "201",
                        Handled = new[] { "a" },
                    }
                )
            );
            await security.SaveChangesAsync();
            await Upgrade(owner);
        });
        await using var db = PlanningDatabase.MessagesContext(isolated.Source);
        db.UserScope = First;
        var settings = await db.Preferences.SingleAsync();
        Assert.Equal(LongList, settings.TaskListId);
        ChoiceRules.Check(ChoiceRules.Of(settings, "google", Address));
        Assert.Equal(
            ("email", "America/Toronto", true, "automatic", true),
            (settings.Channel, settings.Zone, settings.Sorting, settings.Creation, settings.Notices)
        );
        Assert.Equal(MessageNotices.Former, settings.AllowedNotice);
        Assert.NotNull(settings.AllowedUtc);
        Assert.All(
            new[]
            {
                settings.Replies,
                settings.Matching,
                settings.Confirmations,
                settings.Actions,
                settings.Relay,
                settings.Linking,
                settings.Suggestions,
            },
            value => Assert.False(value)
        );
        var mailbox = await db.Mailboxes.SingleAsync();
        Assert.Equal(MailboxIds.Of(First, "google", Address), mailbox.Id);
        Assert.Equal(mailbox.Id, settings.AccountId);
        Assert.Null(mailbox.KeptUtc);
        Assert.Null(mailbox.DisconnectedUtc);
        Assert.NotNull(mailbox.CheckUtc);
        Assert.Equal(Then.AddDays(5), mailbox.WatchedUntilUtc);
        Assert.Equal(Then, mailbox.CheckedUtc);
        Assert.Equal(
            (7, 3, 1, 2, 1, "email_triage_failed"),
            (
                mailbox.Checked,
                mailbox.Skipped,
                mailbox.Ignored,
                mailbox.Created,
                mailbox.Failed,
                mailbox.Error
            )
        );
        // The part that waited goes on where it stopped.
        Assert.Equal("110", mailbox.Position);
        var receipts = await db.Receipts.OrderBy(row => row.ExternalId).ToArrayAsync();
        Assert.Equal(["a", "b"], receipts.Select(row => row.ExternalId));
        Assert.All(receipts, row =>
        {
            Assert.Equal(
                (mailbox.Id, mailbox.Id.ToString("N"), "done"),
                (row.MailboxId, row.Account, row.State)
            );
            Assert.Null(row.Payload);
        });
        Assert.Equal(
            ("failed", "email_denied", Then),
            (receipts[1].Outcome, receipts[1].Reason, receipts[1].FinishedUtc)
        );
        Assert.Empty(await db.Messages.ToListAsync());
        var notice = await db.Notifications.SingleAsync();
        Assert.Equal(
            (Notice, "task", "t", "list", Then),
            (notice.Id, notice.ItemKind, notice.ItemId, notice.ListId, notice.ReadUtc)
        );
        Assert.DoesNotContain("Private reminder", await isolated.Dump());
        db.UserScope = Second;
        settings = await db.Preferences.SingleAsync();
        Assert.False(settings.Sorting);
        Assert.Null(settings.AllowedUtc);
        Assert.Null((await db.Mailboxes.SingleAsync()).CheckUtc);
        Assert.Equal("a", (await db.Receipts.SingleAsync()).ExternalId);
        Assert.Empty(await db.Notifications.ToArrayAsync());
        await using var after = PlanningDatabase.SecurityContext(isolated.Source);
        Assert.Equal("untouched", (await after.UserDocuments.SingleAsync()).Name);
    }

    [PlanningFact]
    public async Task AStoppedWatchKeepsItsFailuresWithoutAssigningThemToAnotherAccount()
    {
        await using var isolated = await database.Isolated(async owner =>
        {
            await Earlier(owner);
            await using var security = PlanningDatabase.SecurityContext(owner);
            security.UserDocuments.Add(
                Document(
                    First,
                    "mail",
                    new
                    {
                        TriageEnabled = true,
                        TaskListId = "first",
                        Zone = "UTC",
                        Failures = new[]
                        {
                            new
                            {
                                MessageId = "x",
                                FailedUtc = Then,
                                Code = "invalid_mail",
                            },
                        },
                    }
                )
            );
            await security.SaveChangesAsync();
            await Upgrade(owner);
        });
        await using var db = PlanningDatabase.MessagesContext(isolated.Source);
        db.UserScope = First;
        Assert.Empty(await db.Mailboxes.ToListAsync());
        var settings = await db.Preferences.SingleAsync();
        Assert.Null(settings.AccountId);
        Assert.Null(settings.AllowedUtc);
        var failure = await db.Receipts.SingleAsync();
        Assert.Equal(
            ("x", "done", "failed", "invalid_message"),
            (failure.ExternalId, failure.State, failure.Outcome, failure.Reason)
        );
        Assert.Null(failure.MailboxId);
    }

    [PlanningFact]
    public async Task TheBellKeepsLongTaskAndListIdsAndUnreadState()
    {
        await using var isolated = await database.Isolated(async owner =>
        {
            await Earlier(owner);
            await using var security = PlanningDatabase.SecurityContext(owner);
            security.UserDocuments.Add(
                Document(
                    First,
                    "notifications",
                    new[]
                    {
                        new
                        {
                            Id = Notice,
                            Kind = "task",
                            Title = "Reminder",
                            RecordId = LongList,
                            ListId = LongList,
                            CreatedUtc = Then,
                            Read = false,
                        },
                    }
                )
            );
            await security.SaveChangesAsync();
            await Upgrade(owner);
        });
        await using var db = PlanningDatabase.MessagesContext(isolated.Source);
        db.UserScope = First;
        var notice = await db.Notifications.SingleAsync();
        Assert.Equal(
            (Notice, LongList, LongList, null),
            (notice.Id, notice.ItemId, notice.ListId, notice.ReadUtc)
        );
    }

    private sealed class OldSchema : _20261229194901_FreeMessages
    {
        public void Build(ModelBuilder builder) => BuildTargetModel(builder);
    }

    private sealed class Former(NpgsqlDataSource source)
        : DbContext(new DbContextOptionsBuilder().UseNpgsql(source).Options)
    {
        protected override void OnModelCreating(ModelBuilder builder)
        {
            new OldSchema().Build(builder);
            // The projection of pg_advisory_xact_lock is not a table.
            builder.Ignore("DayByDay.Common.EntityFramework.Core.DbContext.ModuleDbContext+LockResult");
        }
    }

    // Use the property names from the migration's own model, including the ones that changed later.
    private static void Add<T>(DbContext db, Dictionary<string, object> values) =>
        db.Set<Dictionary<string, object>>(typeof(T).FullName!).Add(values);

    [PlanningFact]
    public async Task EarlierPhoneChoicesKeepTheirAuthorityAndEncryptedValues()
    {
        await using var app = await EncryptionHarness.Start(database, async owner =>
        {
            await Earlier(owner);
            await using var sms = new Former(owner);
            var key = (await TestKeys.Stored(owner).Get(First, default))!;
            Add<PhoneEntry>(
                sms,
                new()
                {
                    ["Id"] = Phone,
                    ["UserId"] = First,
                    ["Provider"] = "simulated",
                    ["Digest"] = "phone",
                    ["Number"] = key.Seal("+14165550100", Phone, "sms.phone.number"),
                    ["SenderName"] = key.Seal("Taylor Grey", Phone, "sms.phone.sender"),
                    ["Zone"] = "America/Toronto",
                    ["Reading"] = true,
                    ["Sorting"] = true,
                    ["Commands"] = false,
                    ["CreatedUtc"] = Then,
                    ["VerifiedUtc"] = Then,
                    ["UpdatedUtc"] = Then,
                }
            );
            await sms.SaveChangesAsync();
            await Upgrade(owner);
        });
        await using var db = PlanningDatabase.MessagesContext(app.Database.Source);
        db.UserScope = First;
        var phone = await db.Phones.SingleAsync();
        Assert.False(phone.Commands);
        var choice = await db.Preferences.SingleAsync();
        Assert.Equal(
            (Phone, "sms", "automatic", MessageNotices.Former),
            (choice.AccountId, choice.Channel, choice.Creation, choice.AllowedNotice)
        );
        Assert.All(
            new[]
            {
                choice.Replies,
                choice.Matching,
                choice.Actions,
                choice.Confirmations,
                choice.Relay,
                choice.Sorting,
                choice.Linking,
                choice.Suggestions,
            },
            value => Assert.True(value)
        );
        var key = (await TestKeys.Stored(app.Database.Source).Get(First, default))!;
        Assert.Equal("Taylor Grey", key.OpenSender(Phone, phone.SenderName));
    }
}
