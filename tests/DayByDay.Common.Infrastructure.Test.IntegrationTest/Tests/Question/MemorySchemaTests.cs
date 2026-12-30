using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Security.Common.Persistence.Entities;
using DayByDay.Tools.Migration.Runners;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Question;

// The memory module was called Knowledge until December 30, 2026. An installation from before then keeps its questions and
// its connected assistants when it is updated, and nothing in its database has the earlier name.
[Collection("planning")]
public sealed class MemorySchemaTests(PlanningDatabase database)
{
    private const string Rows = """
        INSERT INTO knowledge.questions (id, user_id, question, answer, version, created_utc, updated_utc, source, agent, digest)
        VALUES (@question, @user, 'Which seat?', 'Aisle.', 2, '2026-12-28T10:00:00Z', '2026-12-29T10:00:00Z', 'mcp', 'Claude', 'A1');
        INSERT INTO knowledge.tags (id, user_id, name) VALUES (@tag, @user, 'travel');
        INSERT INTO knowledge.question_tags (question_id, tag_id, position) VALUES (@question, @tag, 0);
        INSERT INTO knowledge.question_versions
          (id, user_id, question_id, record_version, operation, operation_id, source, after_json, created_utc)
        VALUES (@version, @user, @question, 1, 'create', gen_random_uuid(), 'web', 'step', '2026-12-28T10:00:00Z');
        """;

    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Question = Guid.NewGuid();
    private static readonly Guid Tag = Guid.NewGuid();
    private static readonly Guid Version = Guid.NewGuid();
    private static readonly Guid Grant = Guid.NewGuid();

    // Everything that the version before the new name had written.
    private static async Task Earlier(NpgsqlDataSource owner)
    {
        await PlanningDatabase.MigrateFormerMemory(owner);
        await using var planning = PlanningDatabase.Context(owner);
        await planning.Database.MigrateAsync();
        await using var sms = PlanningDatabase.SmsContext(owner);
        await sms.Database.MigrateAsync();
        await using var security = PlanningDatabase.SecurityContext(owner);
        await security.Database.MigrateAsync();
        PlanningDatabase.AddUser(owner, User);
        await using var rows = owner.CreateCommand(Rows);
        rows.Parameters.AddWithValue("user", User);
        rows.Parameters.AddWithValue("question", Question);
        rows.Parameters.AddWithValue("tag", Tag);
        rows.Parameters.AddWithValue("version", Version);
        await rows.ExecuteNonQueryAsync();

        const string scopes = "planning:read knowledge:read knowledge:write";
        var later = DateTimeOffset.UnixEpoch.AddYears(80);
        security.OAuthGrants.Add(
            new OAuthGrantEntry
            {
                Id = Grant,
                ClientId = "client",
                UserId = User,
                Scopes = scopes,
                Resource = "https://mcp.example.test/" + User,
                CentralMemory = true,
            }
        );
        foreach (var kind in new[] { "access", "refresh" })
        {
            security.OAuthTokens.Add(
                new OAuthTokenEntry
                {
                    TokenHash = kind,
                    Kind = kind,
                    GrantId = Grant,
                    Scopes = scopes,
                    ExpiresUtc = later,
                }
            );
        }
        security.OAuthRequests.Add(
            new OAuthRequestEntry
            {
                Id = "waiting",
                ClientId = "client",
                RedirectUri = "https://client.example.test/callback",
                Scopes = "knowledge:read",
                CodeChallenge = "challenge",
                ExpiresUtc = later,
            }
        );
        await security.SaveChangesAsync();
    }

    private static async Task Execute(NpgsqlDataSource owner, string statement)
    {
        await using var command = owner.CreateCommand(statement);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> Tables(NpgsqlDataSource owner)
    {
        await using var command = owner.CreateCommand(
            """
            SELECT string_agg(table_schema || '.' || table_name, ' ' ORDER BY table_schema, table_name)
            FROM information_schema.tables WHERE table_schema IN ('knowledge', 'memory')
            """
        );
        return (string)(await command.ExecuteScalarAsync())!;
    }

    [PlanningFact]
    public async Task AnUpdateKeepsTheQuestionsAndTheAssistantsUnderTheNewName()
    {
        await using var isolated = await database.Isolated(async owner =>
        {
            await Earlier(owner);
            await DatabaseMigrationRunner.Update(owner);
            // Once more changes nothing.
            await DatabaseMigrationRunner.Update(owner);
        });
        Assert.DoesNotContain("knowledge", await isolated.Dump(), StringComparison.OrdinalIgnoreCase);

        // The running app reads and changes them with its own permissions.
        await using var memory = PlanningDatabase.MemoryContext(isolated.Source);
        memory.UserScope = User;
        var question = await memory.Questions.Include(row => row.QuestionTags).SingleAsync();
        Assert.Equal(
            (Question, "Which seat?", "Aisle.", 2, "A1", "Claude"),
            (
                question.Id,
                question.Question,
                question.Answer,
                question.Version,
                question.Digest,
                question.Agent
            )
        );
        Assert.Equal(Tag, Assert.Single(question.QuestionTags).TagId);
        Assert.Equal("travel", (await memory.Tags.SingleAsync()).Name);
        Assert.Equal(Version, (await memory.QuestionVersions.SingleAsync()).Id);
        question.Answer = "Window.";
        await memory.SaveChangesAsync();

        const string scopes = "planning:read memory:read memory:write";
        await using var security = PlanningDatabase.SecurityContext(isolated.Source);
        var grant = await security.OAuthGrants.SingleAsync();
        Assert.Equal((Grant, scopes, true), (grant.Id, grant.Scopes, grant.CentralMemory));
        Assert.Equal([scopes, scopes], await security.OAuthTokens.Select(row => row.Scopes).ToArrayAsync());
        Assert.Equal("memory:read", (await security.OAuthRequests.SingleAsync()).Scopes);
    }

    [PlanningFact]
    public async Task AnUpdateThatFailsLeavesTheDatabaseAsItWas()
    {
        await using var isolated = await database.Isolated(async owner =>
        {
            await Earlier(owner);
            // PostgreSQL does not drop a schema that still holds something, here a table that is not one of ours.
            await Execute(owner, "CREATE TABLE knowledge.notes (id int)");
            var before = await Tables(owner);
            await Assert.ThrowsAsync<PostgresException>(() => DatabaseMigrationRunner.Update(owner));
            Assert.Equal(before, await Tables(owner));
            Assert.DoesNotContain("memory.", before);
            await using (var security = PlanningDatabase.SecurityContext(owner))
            {
                Assert.Contains("knowledge:read", (await security.OAuthGrants.SingleAsync()).Scopes);
            }

            await Execute(owner, "DROP TABLE knowledge.notes");
            await DatabaseMigrationRunner.Update(owner);
            Assert.DoesNotContain("knowledge.", await Tables(owner));
        });
    }

    [PlanningFact]
    public async Task ADatabaseWithAnotherHistoryIsLeftAlone()
    {
        await using var isolated = await database.Isolated(async owner =>
        {
            await Earlier(owner);
            await Execute(
                owner,
                """UPDATE knowledge.ef_migrations SET "MigrationId" = '20250101000000_Other' WHERE "MigrationId" LIKE '%_Initial'"""
            );
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                DatabaseMigrationRunner.Update(owner)
            );
            Assert.Equal("Unsupported knowledge migration history.", error.Message);
            Assert.DoesNotContain("memory.", await Tables(owner));

            await Execute(
                owner,
                """UPDATE knowledge.ef_migrations SET "MigrationId" = '20261222055835_Initial' WHERE "MigrationId" LIKE '%_Other'"""
            );
            await DatabaseMigrationRunner.Update(owner);
        });
    }
}
