using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;

// The questions, answers and activity of a user over a whole database and object store: what a copy of them shows, and
// what happens to them when the key is created, changed or lost.
[Collection("planning")]
public sealed class EncryptionDatabaseTests(PlanningDatabase database)
{
    private const int KeyChange = 1;

    private static async Task Refused(string code, int status, Func<Task> act)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(act);
        Assert.Equal((code, status), (error.Message, error.Status));
    }

    // Uses every way to write a question, its answer or a text that can quote them, one second apart. The word is in all of
    // them, and it is a long one: a short word turns up in encrypted text by chance. Answers the archive it saved.
    private static async Task<Guid> Write(EncryptionHarness app, Guid user, string word)
    {
        Task<T> Then<TService, T>(Func<TService, Task<T>> act)
            where TService : notnull
        {
            app.Clock.Advance(TimeSpan.FromSeconds(1));
            return app.As(user, act);
        }

        var id = await app.Ask(
            user,
            $"Where does the {word} live?",
            $"The {word} lives in the house.",
            "animals"
        );
        await Then<IQuestionPatchService, bool>(service =>
            service.Patch(
                id,
                new QuestionPatchDto { Version = 1, AnswerAppend = $"The {word} sleeps at noon." },
                "mcp",
                default
            )
        );
        await Then<IQuestionService, bool>(service =>
            service.Update(
                id,
                new($"Where does the old {word} live?", $"The {word} moved.", ["animals"], 2),
                "web",
                default
            )
        );
        await Then<IQuestionService, QuestionBatchResultDto[]>(service =>
            service.CreateBatch(
                [
                    new(new($"What does the {word} eat?", null, [])),
                    new(new($"Is the {word} old?", $"The {word} is ten.", [])),
                ],
                "mcp",
                default
            )
        );
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var gone = await app.Ask(user, $"Did the {word} leave?", $"The {word} left on Monday.");
        await Then<IQuestionService, bool>(service => service.Delete(gone, 1, default));

        var action = await Then<IActivityService, Guid>(service =>
            service.Start("question_get", "knowledge", $"Reads where the {word} lives.", default)
        );
        await Then<IActivityService, bool>(service =>
            service.Finish(action, "succeeded", "knowledge", "Found.", default)
        );
        await Then<IActivityService, Guid>(service =>
            service.Append(new(action, $"Answered that the {word} lives in the house."), null, default)
        );
        await Then<IMcpIdempotencyService, string?>(service =>
            service.Reserve(
                "ask-about-the-" + word,
                "question_create",
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(word))),
                default
            )
        );
        return await app.Backup(user);
    }

    [PlanningFact]
    public async Task ACopyOfTheDatabaseAndTheFilesShowsNothingOfTheQuestionsOfAUserWithAKey()
    {
        await using var app = await EncryptionHarness.Start(database);
        var user = app.User();
        await Write(app, user, "hippopotamus");
        // The same work of a user without a key proves that the search below finds what is there.
        await Write(app, app.User(encrypted: false), "giraffe");

        var dump = await app.Database.Dump();
        var files = await app.Files();
        Assert.Contains("Where does the giraffe live?", dump);
        Assert.Contains("The giraffe lives in the house.", dump);
        Assert.Contains("animals", dump);
        Assert.DoesNotContain("hippopotamus", dump, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hippopotamus", files, StringComparison.OrdinalIgnoreCase);
        // Every text is sealed. An open question keeps an empty answer.
        var stored = await app.Stored(user);
        Assert.True(stored.Length > 20);
        Assert.All(stored, text => Assert.Equal(1, Convert.FromBase64String(text)[0]));

        // The user and their assistants read it all.
        var reads = await app.Reads(user);
        Assert.Contains("Where does the old hippopotamus live?", reads);
        Assert.Contains("The hippopotamus moved.", reads);
        Assert.Contains("Reads where the hippopotamus lives.", reads);
    }

    [PlanningFact]
    public async Task AUserFromBeforeEncryptionCreatesTheirKeyAndNothingTheyReadChanges()
    {
        await using var app = await EncryptionHarness.Start(database);
        var user = app.User(encrypted: false);
        var backup = await Write(app, user, "hippopotamus");
        // The archive that they saved in an earlier version is plain in the store.
        var saved = await app.Download(user, backup);
        await app.Store.Put(BackupKeys.Folder(user, backup) + BackupFiles.DataName, saved, null, default);
        var before = await app.Reads(user);
        Assert.False((await app.Status(user)).Encrypted);
        Assert.Contains("hippopotamus", await app.Database.Dump());
        Assert.Contains("hippopotamus", await app.Files());

        Assert.True(await app.ChangeKey(user));

        var status = await app.Status(user);
        Assert.Equal(new(true, app.Clock.Now, app.Clock.Now.AddMonths(1)), status);
        Assert.DoesNotContain("hippopotamus", await app.Database.Dump(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hippopotamus", await app.Files(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, await WithoutTheKeyChange(app, user));
        Assert.Equal(saved, await app.Download(user, backup));

        // History from before still takes a change back, and an archive from before is still restored.
        var undone = await app.As<IQuestionHistoryService, QuestionUndoResultDto>(user, service =>
            service.Undo(null, null, default)
        );
        Assert.Equal(
            "The hippopotamus left on Monday.",
            (await app.Question(user, undone.Restored.Single())).Answer
        );
        await app.As<IBackupService, Guid>(user, service => service.Restore(backup, "RESTORE", default));
        Assert.DoesNotContain("hippopotamus", await app.Database.Dump(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hippopotamus", await app.Files(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("The hippopotamus moved.", await app.Reads(user));
        Assert.True((await app.Status(user)).Encrypted);
    }

    // What the user read before the change of the key was recorded.
    private static async Task<string> WithoutTheKeyChange(EncryptionHarness app, Guid user)
    {
        await using var security = PlanningDatabase.SecurityContext(app.Database.Source);
        security.UserScope = user;
        var entry = await security.Activity.SingleAsync(row => row.Action == "encryption_key_change");
        Assert.Equal(("encryption", "succeeded"), (entry.Target, entry.Status));
        security.Activity.Remove(entry);
        Assert.Equal(KeyChange, await security.SaveChangesAsync());
        return await app.Reads(user);
    }

    [PlanningFact]
    public async Task ANewKeyEncryptsEverythingAgainAndTheEarlierOneOpensNothing()
    {
        await using var app = await EncryptionHarness.Start(database);
        var user = app.User();
        await Write(app, user, "hippopotamus");
        // More rows than one part of the work.
        for (var batch = 0; batch < 3; batch++)
        {
            var first = batch * 100;
            await app.As<IQuestionService, QuestionBatchResultDto[]>(user, service =>
                service.CreateBatch(
                    [
                        .. Enumerable
                            .Range(first, 100)
                            .Select(index => new QuestionBatchCreateItemDto(
                                new($"Hippopotamus {index:000}?", $"Stripes {index}.", [])
                            )),
                    ],
                    "mcp",
                    default
                )
            );
        }
        var keys = TestKeys.Stored(app.Database.Source);
        var earlier = (await keys.Get(user, default))!;
        var stored = await app.Stored(user);
        var reads = await app.Reads(user);

        // The key that came with the account does not count for the monthly limit.
        Assert.Equal(new(true), await app.Status(user));
        Assert.True(await app.ChangeKey(user));

        var changed = await app.Stored(user);
        Assert.Equal(stored.Length + 1, changed.Length);
        Assert.False(stored.Intersect(changed).Any());
        Assert.Equal(reads, await WithoutTheKeyChange(app, user));
        var next = (await keys.Get(user, default))!;
        await using (var knowledge = PlanningDatabase.KnowledgeContext(app.Database.Source))
        {
            knowledge.UserScope = user;
            var rows = await knowledge.Questions.AsNoTracking().ToArrayAsync();
            Assert.True(rows.Length > 300);
            Assert.All(rows, row =>
                Assert.Throws<ApiErrorException>(() => earlier.OpenQuestion(row.Id, row.Question))
            );
            Assert.All(rows, row => Assert.EndsWith("?", next.OpenQuestion(row.Id, row.Question)));
        }

        // Once a month: refused one second early with nothing changed, and done on the day.
        var held = await app.Stored(user);
        app.Clock.Now = app.Clock.Now.AddMonths(1).AddSeconds(-1);
        await Refused("key_change_too_soon", 409, () => app.ChangeKey(user));
        Assert.Equal(held, await app.Stored(user));
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null((await app.Status(user)).NextChangeUtc);
        Assert.True(await app.ChangeKey(user));
        Assert.Equal(app.Clock.Now, (await app.Status(user)).ChangedUtc);
        Assert.False(held.Intersect(await app.Stored(user)).Any());
    }

    // The database finds an encrypted question by its digest. Every way to write a question has to keep that digest right, or
    // the same question would be saved twice.
    [PlanningTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AQuestionIsKeptOnceAfterEveryWayToWriteIt(bool encrypted)
    {
        await using var app = await EncryptionHarness.Start(database);
        var user = app.User(encrypted);
        var id = await app.Ask(user, "Where is the café menu?", "In the drawer.");

        async Task Kept(string typed)
        {
            app.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal(id, await app.Ask(user, typed));
        }
        await Kept(" where IS  the cafe menu? ");
        var backup = await app.Backup(user);

        await app.As<IQuestionService, bool>(user, service =>
            service.Update(id, new("Where is the résumé?", "On the desk.", [], 1), "web", default)
        );
        await Kept("where is the RESUME?");
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        await app.As<IQuestionHistoryService, QuestionUndoResultDto>(user, service =>
            service.Undo(id, null, default)
        );
        await Kept("Where is the cafe menu?");
        Assert.True(await app.ChangeKey(user));
        await Kept("Where is the cafe menu?");
        await app.As<IQuestionService, bool>(user, service => service.Delete(id, 3, default));
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        await app.As<IQuestionHistoryService, QuestionUndoResultDto>(user, service =>
            service.Undo(id, null, default)
        );
        await Kept("Where is the cafe menu?");
        await app.As<IBackupService, Guid>(user, service => service.Restore(backup, "RESTORE", default));
        await Kept("Where is the cafe menu?");
        Assert.Equal("In the drawer.", (await app.Question(user, id)).Answer);
    }

    [PlanningTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFailureAtTheLastStepKeepsTheEarlierKeyAndEveryRow(bool encrypted)
    {
        var last = new FailingSealer();
        await using var app = await EncryptionHarness.Start(database);
        await using var broken = app.With(services => services.AddSingleton<IUserDataSealer>(last));
        var user = app.User(encrypted);
        await Write(app, user, "hippopotamus");
        var stored = await app.Stored(user);
        var reads = await app.Reads(user);
        var status = await app.Status(user);

        await Assert.ThrowsAsync<IOException>(() => broken.ChangeKey(user));

        Assert.True(last.Reached);
        Assert.Equal(stored, await app.Stored(user));
        Assert.Equal(reads, await app.Reads(user));
        Assert.Equal(status, await app.Status(user));
        // The user is not left paused, and the next try works.
        await broken.Ask(user, "Does it still work?");
        Assert.True(await app.ChangeKey(user));
    }

    private sealed class FailingSealer : IUserDataSealer
    {
        public bool Reached { get; private set; }

        public string Module => "last";

        public Task Seal(
            Guid userId,
            UserKey? current,
            UserKey next,
            DbTransaction transaction,
            CancellationToken ct
        )
        {
            Reached = true;
            throw new IOException("synthetic");
        }
    }

    [PlanningFact]
    public async Task AKeyChangeTouchesNobodyElseAndNothingOpensForAnotherUser()
    {
        await using var app = await EncryptionHarness.Start(database);
        var user = app.User();
        var other = app.User();
        await Write(app, user, "hippopotamus");
        await Write(app, other, "giraffe");
        var theirs = await app.Stored(other);
        await app.ChangeKey(user);
        Assert.Equal(theirs, await app.Stored(other));
        Assert.Contains("The giraffe moved.", await app.Reads(other));

        // Someone who can write to the database gives this user the text of the other one, and then the key too.
        var mine = await app.Ask(user, "Is this mine?", "Yes.");
        var their = await app.Ask(other, "Is this theirs?", "Yes.");
        await using var knowledge = PlanningDatabase.KnowledgeContext(app.Database.Source);
        var text = await knowledge
            .Questions.IgnoreQueryFilters()
            .Where(row => row.Id == their)
            .Select(row => row.Question)
            .SingleAsync();
        await knowledge
            .Questions.IgnoreQueryFilters()
            .Where(row => row.Id == mine)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Question, text));
        await Refused("encryption_unavailable", 503, () => app.Question(user, mine));
        await using var security = PlanningDatabase.SecurityContext(app.Database.Source);
        var key = await security
            .Users.Where(row => row.Id == other)
            .Select(row => row.EncryptionKey)
            .SingleAsync();
        await security
            .Users.Where(row => row.Id == user)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.EncryptionKey, key));
        await Refused("encryption_unavailable", 503, () => app.Question(user, mine));
        // A plain text is not taken either, so nobody can plant an answer.
        await knowledge
            .Questions.IgnoreQueryFilters()
            .Where(row => row.Id == their)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Answer, "Planted."));
        await Refused("encryption_unavailable", 503, () => app.Question(other, their));
    }

    // The database without its installation key, such as after a restore that forgot it, or a stolen copy.
    [PlanningFact]
    public async Task AnotherInstallationKeyOpensNothingAndMakesNoSecondSetOfKeys()
    {
        await using var app = await EncryptionHarness.Start(database);
        var user = app.User();
        var plain = app.User(encrypted: false);
        await Write(app, user, "hippopotamus");
        await app.Ask(plain, "Is this plain?", "Yes.");
        var stored = await app.Stored(user);
        var another = GrantCipher.For(Convert.ToBase64String(Enumerable.Repeat((byte)7, 32).ToArray()));
        await using (var wrong = app.With(services => services.AddSingleton(another)))
        {
            await Refused("encryption_unavailable", 503, () => wrong.Reads(user));
            await Refused("encryption_unavailable", 503, () => wrong.Ask(user, "May I write?"));
            await Refused("encryption_unavailable", 503, () => wrong.ChangeKey(user));
            await Refused("encryption_unavailable", 503, () => wrong.Backup(user));
            await Refused("encryption_unavailable", 503, () => wrong.ChangeKey(plain));
            // What is not encrypted keeps working, so a person is not locked out of their day.
            Assert.Empty(
                (await wrong.As<ITasksService, TaskPageDto>(user, service => service.List(default))).Tasks
            );
            Assert.Equal(new(false), await wrong.Status(plain));
            Assert.Contains("Is this plain?", await wrong.Reads(plain));
            // The page of the user says why their questions do not open.
            Assert.Equal(new(true, Available: false), await wrong.Status(user));
        }
        // With the right key back, everything is there.
        Assert.Equal(new(true), await app.Status(user));
        Assert.Equal(stored, await app.Stored(user));
        Assert.Contains("The hippopotamus moved.", await app.Reads(user));
        Assert.True(await app.ChangeKey(plain));
    }

    [PlanningFact]
    public async Task TwoChangesAtOnceLeaveOneKeyThatOpensEverything()
    {
        await using var app = await EncryptionHarness.Start(database);
        var user = app.User(encrypted: false);
        await Write(app, user, "hippopotamus");
        var changes = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(async _ =>
                {
                    try
                    {
                        return await app.ChangeKey(user) ? "done" : "";
                    }
                    catch (ApiErrorException error)
                    {
                        return error.Message;
                    }
                })
        );
        Assert.Single(changes, "done");
        Assert.All(changes.Where(change => change != "done"), change =>
            Assert.Contains(change, new[] { "backup_busy", "key_change_too_soon" })
        );
        Assert.Contains("The hippopotamus moved.", await app.Reads(user));
    }
}
