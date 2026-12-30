using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Tools.Migration.Runners;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// What stays private, and what a new key, a backup, another installation, a removed account and the passing of time do to
// messages that wait, to their answers and to opt-outs.
[Collection("planning")]
public sealed class SmsRecoveryTests(PlanningDatabase database)
{
    private const string Ana = "+14165550110";
    private const string Ben = "+14165550111";
    private const string Sam = "+15145550120";
    private const string Event = ConversationEntry.Event;
    private static readonly DateTimeOffset Tomorrow = MessageHarness.Morning.AddHours(28);

    // ---- encryption ----

    [PlanningFact]
    public async Task NothingReadableIsStoredLoggedOrWrittenToTheActivity()
    {
        await using var app = await MessageHarness.StartLive(database);
        const string ana = "+14165550210";
        const string sam = "+15145550220";
        var owner = await app.LiveOwner(ana);
        var guest = await owner.Friend("Samantha Quillfeather", sam);
        var visit = await owner.Event("Dentist with Quillfeather", Tomorrow);
        await owner.Remind(Event, visit);
        await owner.Invite(visit, guest, "Bring the hippopotamus papers", title: true);
        await app.Tick();
        await owner.Reads();
        await app.Receive(sam, "Is the hippopotamus allowed?");
        await app.Tick();
        app.OpenAi.Outputs.Enqueue(
            """{"action":"answer","entry":1,"minutes":null,"words":"The hippopotamus may come"}"""
        );
        await app.Receive(ana, "The hippopotamus may come");
        await app.Tick();
        Assert.Equal("Ana Sample: The hippopotamus may come", (await owner.Last(sam)).Text);
        await app.Receive("+15145550229", "A hippopotamus stranger");
        app.OpenAi.Failure = new ApiErrorException("openai_unavailable", 502);
        await app.Receive(sam, "A hippopotamus that OpenAI does not read");
        await app.Receive(ana, "Another hippopotamus for nobody");
        app.Twilio.Answers.Enqueue(FakeTwilio.Broken(500, "hippopotamus trouble"));
        await app.Tick();
        await app.Pass(TimeSpan.FromHours(2));

        // The titles of events are encrypted by nobody else, so only the text message rows are looked at for them.
        var dump = await app.Database.Dump();
        var start = dump.IndexOf("COPY messages.", StringComparison.Ordinal);
        Assert.True(start > 0);
        var rows = string.Concat(
            dump[start..].Split("COPY ").Where(part => part.StartsWith("messages.", StringComparison.Ordinal))
        );
        string[] secrets =
        [
            "Quillfeather",
            "hippopotamus",
            "Ana Sample",
            "Synthetic email",
            FakeTwilio.PasscodeOfTheProvider,
        ];
        string[] phones = [ana, ana[2..], sam, sam[2..], "5145550229"];
        foreach (var secret in secrets.Concat(phones))
        {
            Assert.DoesNotContain(secret, rows, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(secret, app.Log.Text, StringComparison.OrdinalIgnoreCase);
        }
        foreach (var secret in phones.Append(FakeTwilio.Secret).Append(FakeTwilio.Signing))
        {
            Assert.DoesNotContain(secret, dump);
            Assert.DoesNotContain(secret, app.Log.Text);
        }
        // The log says why OpenAI read nothing, so the test above says something.
        Assert.Contains("OpenAI did not read a message (openai_unavailable).", app.Log.Text);
        var activity = System.Text.Json.JsonSerializer.Serialize(
            (await app.Activity(owner.Id)).Items.Where(item =>
                item.Action.StartsWith("sms_") || item.Action.StartsWith("messages_")
            )
        );
        Assert.Contains("messages_answer", activity);
        foreach (var secret in new[] { "Samantha", "hippopotamus", "Synthetic email" }.Concat(phones))
        {
            Assert.DoesNotContain(secret, activity, StringComparison.OrdinalIgnoreCase);
        }
    }

    [PlanningFact]
    public async Task ANewKeyChangesEveryRowAndNoConversationNotices()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var sent = await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await app.Settle();
        await ana.Answer(sent.ThreadId, "Are you coming?");
        // Someone removed long ago keeps empty columns.
        var lee = await ana.Friend("Lee Guest", "+15145550121");
        await ana.Do(service => service.RemoveParticipant(lee, default));
        await using (var db = app.Db(ana.Id))
        {
            await db
                .Participants.Where(row => row.Id == lee)
                .ExecuteUpdateAsync(set =>
                    set.SetProperty(row => row.Name, "").SetProperty(row => row.Address, "")
                );
        }
        var before = await Sealed(app, ana.Id);
        await app.As<IEncryptionService, bool>(ana.Id, service => service.ChangeKey(default));
        var after = await Sealed(app, ana.Id);
        Assert.Equal(before.Length, after.Length);
        Assert.Empty(before.Intersect(after));

        // The message that waited goes out, and an answer to one of before still finds its conversation.
        await app.Settle();
        var last = await ana.Last(Sam);
        Assert.Equal(MessageStates.Delivered, last.State);
        Assert.Contains("Are you coming?", last.Text);
        await ana.Says("CONFIRM", sam);
        Assert.NotNull((await ana.Thread(sent.ThreadId)).Thread.ConfirmedUtc);
        Assert.Equal("Sam Guest", Assert.Single((await ana.Status()).Participants).Name);
        Assert.Equal(
            "Synthetic email of today",
            (await ana.Phone(service => service.Consents(sam, default)))[0].Evidence
        );
    }

    // Every encrypted value of a user, as it is stored.
    private static async Task<string[]> Sealed(MessageHarness app, Guid user)
    {
        await using var db = app.Db(user);
        string[][] all =
        [
            await db.Phones.Select(row => row.Number).ToArrayAsync(),
            await db.Phones.Select(row => row.SenderName).ToArrayAsync(),
            await db.Verifications.Select(row => row.Number).ToArrayAsync(),
            await db.Participants.Where(row => row.Name != "").Select(row => row.Name).ToArrayAsync(),
            await db.Participants.Where(row => row.Name != "").Select(row => row.Address).ToArrayAsync(),
            await db.Consents.Where(row => row.Evidence != null).Select(row => row.Evidence!).ToArrayAsync(),
            await db.Conversations.Select(row => row.Title).ToArrayAsync(),
            await db.Messages.Select(row => row.Body).ToArrayAsync(),
            await db.Dispatches.Select(row => row.Recipient).ToArrayAsync(),
        ];
        Assert.All(all, Assert.NotEmpty);
        return [.. all.SelectMany(values => values)];
    }

    [PlanningFact]
    public async Task AnAccountWithoutAKeyHasNoTextMessages()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User(encrypted: false);
        await app.Assign(await app.SimulatedLine(), ana);
        Assert.Equal("no_key", (await ana.Status()).Problem);
        await MessageHarness.Refused("messages_key_required", 409, () => ana.Ask(Ana));
        await MessageHarness.Refused("messages_key_required", 409, () => ana.Guest("Sam", Sam));
        await app.As<IEncryptionService, bool>(ana.Id, service => service.ChangeKey(default));
        await ana.Connect(Ana);
        Assert.Null((await ana.Status()).Problem);
    }

    // ---- backup and restore ----

    [PlanningFact]
    public async Task ABackupHoldsNothingOfTextMessagesAndARestoreReplaysNothing()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var ben = await app.Owner(Ben);
        var sam = await ana.Friend("Samantha Quillfeather", Sam);
        var visit = await ana.Event("Lunch", Tomorrow);
        await ana.Remind(Event, visit);
        var sent = await ana.Invite(visit, sam, "Bring the hippopotamus papers");
        await app.Settle();
        var backup = await app.As<IBackupService, Guid>(ana.Id, service => service.Create(default));
        var archive = await app.As<IBackupService, string>(ana.Id, async service =>
        {
            var file = await service.Download(backup, default);
            await using var content = file.Content;
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy);
            // The archive is one that can be read, so what is missing below really is missing.
            Assert.Contains(BackupArchive.Decode(copy.ToArray()).Planning.Events, row =>
                row.Title == "Lunch"
            );
            return Encoding.UTF8.GetString(copy.ToArray());
        });
        // The activity says that a message was sent, without the person or the text.
        foreach (
            var secret in new[] { Ana[2..], Sam[2..], "Quillfeather", "hippopotamus", "Synthetic email" }
        )
        {
            Assert.DoesNotContain(secret, archive, StringComparison.OrdinalIgnoreCase);
        }

        // Later a message waits, the person opts out at the other user's number, and then the backup comes back.
        app.Settings[Variables.SmsStop] = "1";
        await ana.Answer(sent.ThreadId, "Are you coming?");
        var his = await ben.Friend("Sam", Sam);
        await ben.Says("STOP", his);
        await app.As<IBackupService, Guid>(ana.Id, service => service.Restore(backup, "RESTORE", default));
        app.Settings[Variables.SmsStop] = "0";
        var waiting = (await ana.Last(Sam));
        Assert.Contains(waiting.State, new[] { MessageStates.Cancelled, MessageStates.Suppressed });
        var letters = (await ana.Letters()).Length;
        await app.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(letters, (await ana.Letters()).Length);
        Assert.True(Assert.Single((await ana.Status()).Participants).Suppressed);
        Assert.Equal("closed", (await ana.Thread(sent.ThreadId)).Problem);

        // A word about the earlier event confirms nothing, and the reminder follows the event that came back.
        await ana.Says("CONFIRM", sam);
        var word = (await ana.Threads()).Items[0];
        Assert.Equal((null, "CONFIRM", null), (word.ItemKind, word.LastText, word.ConfirmedUtc));
        Assert.Null((await ana.Thread(sent.ThreadId)).Thread.ConfirmedUtc);
        Assert.Equal("Lunch", (await ana.Event(visit)).Title);
        await app.Pass(TimeSpan.FromHours(27));
        Assert.StartsWith("DayByDay reminder:", (await ana.Last(Ana)).Text);
        // Ben is another user, and nothing of theirs changed.
        Assert.True((await ben.Status()).Phone!.Reminders);
    }

    [PlanningFact]
    public async Task AnotherInstallationSendsNothingBeforeAnAdminReleasesIt()
    {
        await using var app = await MessageHarness.StartLive(database);
        const string sam = "+15145550220";
        const string lee = "+15145550221";
        var ana = await app.LiveOwner("+14165550210");
        var guest = await ana.Friend("Sam", sam);
        var other = await ana.Friend("Lee", lee);
        var sent = await ana.Invite(await ana.Event("Lunch", Tomorrow), guest);
        await app.Tick();
        await app.Receive(lee, "STOP");
        await ana.Answer(sent.ThreadId, "Are you coming?");
        await ana.Ask("+14165550210");

        // The database starts in a second installation, while the first one may have sent all of it.
        await using var second = app.Another("second");
        var owner = new MessageOwner(second, ana.Id);
        await second.Tick(maintain: true);
        await second.Pass(TimeSpan.FromMinutes(10));
        Assert.Single(app.Twilio.Outbound);
        var status = await owner.Status();
        Assert.Equal(("stopped", null, null), (status.Problem, status.Phone, status.Verification));
        Assert.Equal((MessageStates.Cancelled, "restored"), State((await owner.Last(sam))));
        Assert.True(status.Participants.Single(item => item.Id == other).Suppressed);
        var overview = await second.Admin(service => service.Overview(default));
        Assert.True(overview.Held);
        Assert.False(overview.Checks.Single(check => check.Code == "installation").Ready);
        await MessageHarness.Refused("sms_stopped", 409, () => owner.Ask("+14165550210"));

        // Released only when the opt-outs since the copy are known.
        app.Twilio.Arrived(sam, "+16045550200", "STOP");
        app.Twilio.Unreachable = true;
        await MessageHarness.Refused("sms_provider_unavailable", 502, () =>
            second.Admin(service => service.Release(default))
        );
        Assert.True((await second.Admin(service => service.Overview(default))).Held);
        app.Twilio.Unreachable = false;
        Assert.True(await second.Admin(service => service.Release(default)));
        Assert.False(await second.Admin(service => service.Release(default)));
        Assert.All((await owner.Status()).Participants, item => Assert.True(item.Suppressed));

        // The guest answers the message that they still have on their phone, and the user reads it. Nothing is sent for it.
        await second.Receive("+15145550220", "CONFIRM");
        await second.Tick(maintain: true);
        Assert.NotNull((await owner.Thread(sent.ThreadId)).Thread.ConfirmedUtc);
        Assert.Single(app.Twilio.Outbound);
        // The phone is proved again.
        await owner.Connect("+14165550210", FakeTwilio.PasscodeOfTheProvider);
        await second.Tick(maintain: true);
        Assert.Single(app.Twilio.Outbound);
        Assert.Null((await owner.Status()).Problem);
    }

    private static (string, string?) State(MessageHarness.Letter letter) => (letter.State, letter.Reason);

    // ---- accounts ----

    [PlanningFact]
    public async Task ARemovedAccountLeavesOnlyTheOptOutsOfOtherPeople()
    {
        await using var app = await MessageHarness.StartLive(database);
        var ana = await app.LiveOwner("+14165550210");
        var ben = await app.LiveOwner("+14165550211", "+16045550201");
        var sam = await ana.Friend("Sam", "+15145550220");
        var lee = await ana.Friend("Lee", "+15145550221");
        await ben.Friend("Lee", "+15145550221");
        await ana.Remind(Event, await ana.Event("Walk", Tomorrow));
        await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await app.Tick();
        var message = Assert.Single(app.Twilio.Outbound);
        await app.Receive("+15145550221", "STOP");
        await ana.Invite(await ana.Event("Dinner", Tomorrow), sam);
        await ana.Agreed(lee, granted: false);

        await app.As<IUserService, bool>(app.AdminId, service => service.Remove(ana.Id, default));
        await using var db = app.Db(ana.Id);
        int[] left =
        [
            await db.Phones.CountAsync(),
            await db.Verifications.CountAsync(),
            await db.Participants.CountAsync(),
            await db.Consents.CountAsync(),
            await db.Conversations.CountAsync(),
            await db.Messages.CountAsync(),
            await db.Dispatches.CountAsync(),
            await db.Attempts.CountAsync(),
            await db.Transitions.CountAsync(),
            await db.Receipts.CountAsync(),
            await db.Reminders.CountAsync(),
            await db.Assignments.CountAsync(),
        ];
        Assert.All(left, count => Assert.Equal(0, count));
        await app.Tick(maintain: true);
        Assert.Single(app.Twilio.Outbound);
        // A status that comes now belongs to nobody.
        Assert.False(await app.Report(message, "delivered"));
        // The opt-out still counts for the number of someone else, and the number of the account waits.
        Assert.True(Assert.Single((await ben.Status()).Participants).Suppressed);
        var line = (await app.Admin(service => service.Overview(default))).Lines[0];
        Assert.Equal((2, null), (line.Generation, line.Assignment));
        Assert.NotNull(line.QuarantineUntilUtc);
    }

    [PlanningFact]
    public async Task ADisabledAccountNeitherSendsNorReadsAnything()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam", Sam);
        await ana.Remind(Event, await ana.Event("Walk", Tomorrow));
        await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await app.As<IUserService, bool>(app.AdminId, service => service.Disable(ana.Id, true, default));
        await app.Settle();
        Assert.Equal((MessageStates.Cancelled, "account_disabled"), State((await ana.Last(Sam))));
        await app.Pass(TimeSpan.FromHours(27));
        Assert.Single(await ana.Letters());
        // Enabled again, the reminder still comes, because the walk has not begun.
        await app.As<IUserService, bool>(app.AdminId, service => service.Disable(ana.Id, false, default));
        await app.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal(MessageEntry.Reminder, (await ana.Last(Ana)).Kind);
    }

    // ---- the passing of time ----

    [PlanningFact]
    public async Task WhatIsOldGoesAndTheProofOfConsentStays()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam", Sam);
        var lee = await ana.Friend("Lee", "+15145550121");
        await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await app.Settle();
        await ana.Says("Hello?", sam);
        await ana.Says("CONFIRM", sam);
        await ana.Do(service => service.RemoveParticipant(lee, default));
        await ana.Phone(service => service.Disconnect(default));
        // Typed once and never proved.
        app.Caller.SignedInUtc = app.Clock.Now;
        await ana.Ask("+14165550119");

        await app.Pass(TimeSpan.FromDays(179));
        Assert.Single((await ana.Threads()).Items);
        await app.Pass(TimeSpan.FromDays(2));
        Assert.Empty((await ana.Threads()).Items);
        Assert.Empty(await ana.Reviews());
        await using var db = app.Db(ana.Id);
        Assert.Equal(
            (0, 0, 0, 0, 0),
            (
                await db.Messages.CountAsync(),
                await db.Attempts.CountAsync(),
                await db.Receipts.CountAsync(),
                await db.Verifications.CountAsync(),
                await db.Phones.CountAsync()
            )
        );
        Assert.Equal("", (await db.Participants.SingleAsync(row => row.Id == lee)).Address);
        Assert.Single((await ana.Status()).Participants);
        Assert.Contains(await db.Consents.ToArrayAsync(), row => row.ParticipantId == lee && row.Granted);
        // Nothing is left to do for this account.
        Assert.Empty(await app.Machine<IMessageWorkService, Guid[]>(service => service.Users(true, default)));
    }

    // ---- an update of an earlier installation ----

    [PlanningFact]
    public async Task ADatabaseFromBeforeTextMessagesGetsThemAndKeepsItsRows()
    {
        var user = Guid.NewGuid();
        await using var isolated = await database.Isolated(async owner =>
        {
            await Earlier(owner);
            PlanningDatabase.AddUser(owner, user);
            await DatabaseMigrationRunner.Update(owner);
            // Once more changes nothing.
            await DatabaseMigrationRunner.Update(owner);
        });
        await using var security = PlanningDatabase.SecurityContext(isolated.Source);
        Assert.Equal(user, await security.Users.Select(row => row.Id).SingleAsync());
        await using var sms = PlanningDatabase.MessagesContext(isolated.Source);
        Assert.Equal(0, await sms.Lines.CountAsync());
    }

    [PlanningFact]
    public async Task ADatabaseWithOnlyAPartOfTheFirstModulesIsLeftAlone()
    {
        await using var isolated = await database.Isolated(async owner =>
        {
            await using (var security = PlanningDatabase.SecurityContext(owner))
            {
                await security.Database.MigrateAsync();
            }
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                DatabaseMigrationRunner.Update(owner)
            );
            Assert.StartsWith("Incomplete database.", error.Message);
        });
    }

    // The three modules that every earlier installation has.
    private static async Task Earlier(NpgsqlDataSource owner)
    {
        await using var planning = PlanningDatabase.Context(owner);
        await planning.Database.MigrateAsync();
        await PlanningDatabase.MigrateFormerMemory(owner);
        await using var security = PlanningDatabase.SecurityContext(owner);
        await security.Database.MigrateAsync();
    }
}
