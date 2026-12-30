using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Memory.Business.Question.Abstractions;
using DayByDay.Models.Memory.Dtos.Question;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Tools.Migration.Runners;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;

// An installation from before encryption is updated with what its users already have. Their text stays readable and plain
// until each of them creates their key.
[Collection("planning")]
public sealed class EncryptionUpgradeTests(PlanningDatabase database)
{
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Question = Guid.NewGuid();

    // The rows that the version before this one wrote. PostgreSQL gives JSON back with another order and spacing.
    private const string Rows = """
        INSERT INTO security.users (id, email, role, created_utc)
        VALUES (@user, 'before@example.test', 'user', '2026-12-22T10:00:00Z');
        INSERT INTO knowledge.questions (id, user_id, question, answer, version, created_utc, updated_utc, source, agent)
        VALUES (@question, @user, 'Where is the café menu?', 'In the drawer.', 2, '2026-12-22T10:00:00Z', '2026-12-23T10:00:00Z', 'mcp', 'Claude');
        INSERT INTO knowledge.tags (id, user_id, name) VALUES (@tag, @user, 'home');
        INSERT INTO knowledge.question_tags (question_id, tag_id, position) VALUES (@question, @tag, 0);
        INSERT INTO knowledge.question_versions
          (id, user_id, question_id, record_version, operation, operation_id, source, before_json, after_json, created_utc)
        VALUES
          (gen_random_uuid(), @user, @question, 1, 'create', gen_random_uuid(), 'web', NULL,
           '{"question":"Where is the café menu?","answer":"In the cupboard.","tags":["home"],"createdUtc":"2026-12-22T10:00:00+00:00","source":"mcp"}',
           '2026-12-22T10:00:00Z'),
          (gen_random_uuid(), @user, @question, 2, 'update', gen_random_uuid(), 'mcp',
           '{"question":"Where is the café menu?","answer":"In the cupboard.","tags":["home"],"createdUtc":"2026-12-22T10:00:00+00:00","source":"mcp"}',
           '{"question":"Where is the café menu?","answer":"In the drawer.","tags":["home"],"createdUtc":"2026-12-22T10:00:00+00:00","source":"mcp"}',
           '2026-12-23T10:00:00Z');
        INSERT INTO security.activity
          (id, user_id, source, action, status, target, detail, outcome, changes_json, started_utc, finished_utc)
        VALUES
          (gen_random_uuid(), @user, 'web', 'question_update', 'succeeded', @question::text, 'Moved to the drawer.', 'Changes saved.',
           '[{"field":"answer","before":"In the cupboard.","after":"In the drawer."}]', '2026-12-23T10:00:00Z', '2026-12-23T10:00:00Z');
        INSERT INTO security.mcp_idempotency (user_id, key, action, hash, result, created_utc)
        VALUES (@user, 'done-1', 'task_create', 'A', '{"id":"kept"}', now()), (@user, 'sent-1', 'mail_send', 'B', NULL, now());
        """;

    private static async Task Earlier(NpgsqlDataSource owner)
    {
        await PlanningDatabase.MigrateFormerMemory(owner, "20261222183607_Agent");
        await using (var planning = PlanningDatabase.Context(owner))
        await using (var security = PlanningDatabase.SecurityContext(owner))
        {
            await planning.GetService<IMigrator>().MigrateAsync("20261222183610_Agent");
            await security.GetService<IMigrator>().MigrateAsync("20261223195923_CentralMemory");
        }
        await using var rows = owner.CreateCommand(Rows);
        rows.Parameters.AddWithValue("user", User);
        rows.Parameters.AddWithValue("question", Question);
        rows.Parameters.AddWithValue("tag", Guid.NewGuid());
        await rows.ExecuteNonQueryAsync();
        await DatabaseMigrationRunner.Update(owner);
    }

    [PlanningFact]
    public async Task AnUpdatedInstallationReadsItsOldRowsAndEncryptsThemWithTheFirstKey()
    {
        await using var app = await EncryptionHarness.Start(database, Earlier);

        async Task Reads(string answer)
        {
            var question = await app.Question(User, Question);
            Assert.Equal(("Where is the café menu?", answer), (question.Question, question.Answer));
            Assert.Equal(["home"], question.Tags);
            // The search still ignores accents, in memory now.
            var found = await app.As<IQuestionService, QuestionPageDto>(User, service =>
                service.List("CAFE MENU", null, false, 0, 10, default, ignoreAccents: true)
            );
            Assert.Equal(Question, Assert.Single(found.Items).Id);
            Assert.Contains("Moved to the drawer.", await app.ReadableActivity(User));
        }

        // Nothing is encrypted without the person, and everything works as before.
        Assert.False((await app.Status(User)).Encrypted);
        await Reads("In the drawer.");
        Assert.Contains("Moved to the drawer.", await app.Database.Dump());

        Assert.True(await app.ChangeKey(User));
        await Reads("In the drawer.");
        var dump = await app.Database.Dump();
        foreach (var text in new[] { "Where is", "drawer", "cupboard", "cafe menu" })
        {
            Assert.DoesNotContain(text, dump, StringComparison.OrdinalIgnoreCase);
        }

        // A change from before the update is taken back.
        await app.As<IQuestionHistoryService, QuestionUndoResultDto>(User, service =>
            service.Undo(Question, null, default)
        );
        await Reads("In the cupboard.");
        Assert.NotNull(await TestKeys.Stored(app.Database.Source).Get(User, default));
    }

    // An update restarts DayByDay, so it can interrupt a call that an assistant then sends again with the same key.
    [PlanningFact]
    public async Task ACallThatTheUpdateInterruptedIsNotMadeTwice()
    {
        await using var app = await EncryptionHarness.Start(database, Earlier);
        Task<string?> Again(string key, string action, string hash) =>
            app.As<IMcpIdempotencyService, string?>(User, service =>
                service.Reserve(key, action, hash, default)
            );
        async Task Refused(string code, Func<Task> call) =>
            Assert.Equal(code, (await Assert.ThrowsAsync<ApiErrorException>(call)).Message);

        Assert.Equal("{\"id\":\"kept\"}", await Again("done-1", "task_create", "A"));
        // Nobody knows if this email left, so it is not sent again.
        await Refused("idempotency_key_pending", () => Again("sent-1", "mail_send", "B"));
        Assert.Null(await Again("new-1", "task_create", "A"));
        await app.ChangeKey(User);
        await Refused("idempotency_key_reused", () => Again("done-1", "task_create", "A"));
        await Refused("idempotency_key_reused", () => Again("sent-1", "mail_send", "B"));
        await Refused("idempotency_key_reused", () => Again("new-1", "task_create", "A"));
    }
}
