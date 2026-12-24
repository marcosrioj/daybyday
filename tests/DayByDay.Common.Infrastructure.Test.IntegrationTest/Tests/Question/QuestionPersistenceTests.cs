using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Business.Question.Projections;
using DayByDay.Knowledge.Business.Question.Queries.ListQuestions;
using DayByDay.Knowledge.Business.Question.Queries.ListTags;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Question;

public sealed class QuestionPersistenceTests
{
    [Theory]
    [InlineData("web")]
    [InlineData("mcp")]
    public async Task CreationUsesTheCallersChannelAndStartsAtVersionOne(string source)
    {
        await using var db = OfflineDatabase();
        var row = CreateQuestionCommandHandler.NewEntry(
            new(new(" Where? ", " ", []), source),
            DateTimeOffset.UtcNow,
            Guid.NewGuid()
        );
        Assert.NotEqual(Guid.Empty, row.Id);
        Assert.Equal(source, row.Source);
        Assert.Equal("Where?", row.Question);
        Assert.Null(row.Answer);
        Assert.Empty(row.QuestionTags);
        Assert.Equal(1, row.Version);
        Assert.Equal(TimeSpan.Zero, row.CreatedUtc.Offset);
        Assert.Equal(row.CreatedUtc, row.UpdatedUtc);
        Assert.True(db.Entry(row).Property(q => q.Version).Metadata.IsConcurrencyToken);
    }

    [Fact]
    public void SharedTagsUseExistingIdsAndKeepTheirPositionPerQuestion()
    {
        var tag = new Tag { Id = Guid.NewGuid(), Name = "work" };
        var row = CreateQuestionCommandHandler.NewEntry(
            new(new("Where?", null, []), "mcp"),
            DateTimeOffset.UtcNow,
            Guid.NewGuid()
        );
        QuestionTags.Link(row, ["city", "work"], new Dictionary<string, Tag> { [tag.Name] = tag });

        var links = row.QuestionTags.OrderBy(link => link.Position).ToArray();
        Assert.Equal(2, links.Length);
        Assert.Equal("city", links[0].Tag.Name);
        Assert.NotEqual(Guid.Empty, links[0].TagId);
        Assert.Same(tag, links[1].Tag);
        Assert.Equal(tag.Id, links[1].TagId);
        Assert.All(links, link => Assert.Equal(row.Id, link.QuestionId));
    }

    [Fact]
    public void ChangesPreserveSavedTagOrderAndTheOriginalValuesAfterLinksAreRemoved()
    {
        var row = CreateQuestionCommandHandler.NewEntry(
            new(new(" Where? ", " Studio ", []), "web"),
            DateTimeOffset.UtcNow,
            Guid.NewGuid()
        );
        QuestionTags.Link(row, ["work", "city"], new Dictionary<string, Tag>());
        var first = row.QuestionTags.First();
        row.QuestionTags.Remove(first);
        row.QuestionTags.Add(first);
        var before = QuestionFields.Of(QuestionSnapshot.Of(row, null));
        row.QuestionTags.Clear();
        row.Question = "When?";
        row.Answer = null;

        var changes = before.ChangesTo(QuestionFields.Of(QuestionSnapshot.Of(row, null)));
        Assert.Equal(new FieldChange("Question", "Where?", "When?"), changes[0]);
        Assert.Equal(new FieldChange("Answer", "Studio", null), changes[1]);
        Assert.Equal(new FieldChange("Tags", "work, city", null), changes[2]);
        var deletion = before.ChangesTo(null);
        Assert.All(deletion, change => Assert.Null(change.After));
        Assert.Equal(changes.Select(change => change.Before), deletion.Select(change => change.Before));
    }

    [Fact]
    public async Task AnEditLostBetweenReadingAndWritingReportsAConflict()
    {
        await using var db = OfflineDatabase(conflict: true);
        var failure = await Assert.ThrowsAsync<ApiErrorException>(() => QuestionWrites.Save(db, default));
        Assert.Equal(409, failure.Status);
        Assert.Equal("revision_conflict", failure.Message);
    }

    // The database holds the text encrypted, so it filters by everything else and never compares the text.
    [Fact]
    public void PostgreSqlFiltersByTagAndStateAndLeavesTheTextAlone()
    {
        using var db = OfflineDatabase();
        var sql = Sql(db, new("CAFÉ", "Work", true, 10, 20));
        Assert.Contains("EXISTS", sql);
        Assert.Contains("question_tags", sql);
        Assert.Contains("answer IS NULL", sql);
        Assert.Contains("ORDER BY", sql);
        Assert.DoesNotContain("LIKE", sql);
        Assert.DoesNotContain("CAFÉ", sql);
        Assert.DoesNotContain("lower(", sql);
    }

    [Fact]
    public void PostgreSqlGroupsTagsAndReturnsOnlyTheRequestedPageOfCounts()
    {
        using var db = OfflineDatabase();
        var handler = new ListTagsQueryHandler(db);
        var sql = handler.Build(new("fo_cus", 25, 25)).ToQueryString();
        Assert.Contains("question_tags", sql);
        Assert.Contains("FROM knowledge.tags", sql);
        Assert.Contains("user_id = @ef_filter__UserScope", sql);
        Assert.Contains("GROUP BY", sql);
        Assert.Contains("ORDER BY", sql);
        Assert.Contains("LIMIT", sql);
        Assert.Contains("OFFSET", sql);
        Assert.DoesNotContain("answer", sql);
    }

    // The order by name starts from the newest update too, because the names are compared after they are opened.
    [Theory]
    [InlineData(null, "ORDER BY q.updated_utc DESC, q.id DESC")]
    [InlineData("updated", "ORDER BY q.updated_utc DESC, q.id DESC")]
    [InlineData("name", "ORDER BY q.updated_utc DESC, q.id DESC")]
    [InlineData("unanswered", "ORDER BY q.answer IS NULL DESC, q.updated_utc DESC, q.id DESC")]
    public void QuestionOrderIsChosenByTheServer(string? sort, string expected)
    {
        using var db = OfflineDatabase();
        Assert.Contains(expected, Sql(db, new(null, null, false, 0, 25, Sort: sort)));
    }

    [Fact]
    public void TheTotalCountsFilteredRowsWithoutOrderingOrPaging()
    {
        using var db = OfflineDatabase();
        var query = new ListQuestionsQuery(null, "work", true, 50, 25);
        var sql = Questions(db).Filter(query).ToQueryString();
        Assert.Contains("IS NULL", sql);
        Assert.DoesNotContain("ORDER BY", sql);
        Assert.DoesNotContain("LIMIT", sql);
        Assert.DoesNotContain("OFFSET", sql);
    }

    [Fact]
    public void TagsCanBeOrderedByUsageBeforePaging()
    {
        using var db = OfflineDatabase();
        var handler = new ListTagsQueryHandler(db);
        var count = handler.Build(new(null, 0, 10, "count")).ToQueryString();
        Assert.Contains("ORDER BY count(*)::int DESC, t0.name", count);
        Assert.Contains("LIMIT", count);
        var name = handler.Build(new(null, 0, 10)).ToQueryString();
        Assert.DoesNotContain("DESC", name);
    }

    [Fact]
    public void UnknownOrdersAreRejected()
    {
        using var db = OfflineDatabase();
        Invalid(() => Questions(db).Filter(new(null, null, false, 0, 25, Sort: "oldest")));
        Invalid(() => new ListTagsQueryHandler(db).Build(new(null, 0, 25, "updated")));
        Invalid(() => new ListTagsQueryHandler(db).Build(new(null, 0, 25, "unanswered")));
    }

    [Fact]
    public void LinkedQuestionsUseTheExactTagId()
    {
        using var db = OfflineDatabase();
        var sql = Sql(db, new(null, null, false, 10, 5, Guid.NewGuid()));
        Assert.Contains("EXISTS", sql);
        Assert.Contains("tag_id", sql);
    }

    [Fact]
    public void UpdatedRangeIncludesItsStartAndExcludesItsEnd()
    {
        using var db = OfflineDatabase();
        var from = new DateTimeOffset(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
        var before = new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero);
        var sql = Sql(db, new(null, null, false, 0, 25, null, from, before));
        Assert.Contains("updated_utc >=", sql);
        Assert.Contains("updated_utc <", sql);
        // An offset instant is stored as UTC, so a local-time request matches the same moment.
        var local = new ListQuestionsQuery(
            null,
            null,
            false,
            0,
            25,
            null,
            from.ToOffset(TimeSpan.FromHours(-8)),
            null
        );
        var open = Sql(db, local);
        Assert.Contains("updated_utc >=", open);
        Assert.DoesNotContain("updated_utc <", open);
    }

    [Fact]
    public void UpdatedRangeMustHoldAtLeastOneInstant()
    {
        using var db = OfflineDatabase();
        var handler = Questions(db);
        var moment = new DateTimeOffset(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
        Invalid(() => handler.Filter(new(null, null, false, 0, 25, null, moment, moment)));
        Invalid(() => handler.Filter(new(null, null, false, 0, 25, null, moment.AddHours(1), moment)));
    }

    [Theory]
    [InlineData(-1, 50)]
    [InlineData(0, 0)]
    [InlineData(0, 101)]
    public async Task BothQueriesRejectUnboundedOrNegativePages(int offset, int limit)
    {
        await using var db = OfflineDatabase();
        await Invalid(db, new(null, null, false, offset, limit));
        Invalid(() => new ListTagsQueryHandler(db).Build(new(null, offset, limit)));
    }

    [Fact]
    public async Task BothQueriesRejectInvalidFilters()
    {
        await using var db = OfflineDatabase();
        var tags = new ListTagsQueryHandler(db);
        await Invalid(db, new(new string('x', 101), null, false, 0, 25));
        await Invalid(db, new(null, "work?", false, 0, 25));
        await Invalid(db, new("bad\0input", null, false, 0, 25));
        Invalid(() => tags.Build(new(new string('x', 49), 0, 25)));
        Invalid(() => tags.Build(new("bad\0input", 0, 25)));
    }

    private static ListQuestionsQueryHandler Questions(KnowledgeDbContext db) => new(db, TestKeys.Encrypted);

    // What the database is asked for: the filtered rows in their order.
    private static string Sql(KnowledgeDbContext db, ListQuestionsQuery query) =>
        ListQuestionsQueryHandler.Order(Questions(db).Filter(query), query.Sort).ToQueryString();

    // Refused before the database is asked for anything.
    private static async Task Invalid(KnowledgeDbContext db, ListQuestionsQuery query)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => Questions(db).Handle(query, default));
        Assert.Equal("invalid_question_filter", error.Message);
    }

    private static void Invalid(Action action)
    {
        var error = Assert.Throws<ApiErrorException>(action);
        Assert.Equal("invalid_question_filter", error.Message);
    }

    private static KnowledgeDbContext OfflineDatabase(bool conflict = false) =>
        new(
            new DbContextOptionsBuilder<KnowledgeDbContext>()
                .UseNpgsql(KnowledgeDbContext.ConfigurePostgres)
                .AddInterceptors(new OfflineSave(conflict))
                .Options
        );

    private sealed class OfflineSave(bool conflict) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) =>
            conflict
                ? throw new DbUpdateConcurrencyException()
                : ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
    }
}
