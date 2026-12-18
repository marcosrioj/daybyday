using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;
using DayByDay.Knowledge.Business.Question.Persistence;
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
    [InlineData("api")]
    [InlineData("mcp")]
    public async Task CreationUsesTheCallersChannelAndStartsAtVersionOne(string source)
    {
        await using var db = OfflineDatabase();
        var row = CreateQuestionCommandHandler.NewEntry(
            new(new(" Where? ", " ", []), source),
            DateTimeOffset.UtcNow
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
            new(new("Where?", null, []), "api"),
            DateTimeOffset.UtcNow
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
    public async Task AnEditLostBetweenReadingAndWritingReportsAConflict()
    {
        await using var db = OfflineDatabase(conflict: true);
        var failure = await Assert.ThrowsAsync<ApiErrorException>(() => QuestionWrites.Save(db, default));
        Assert.Equal(409, failure.Status);
        Assert.Equal("revision_conflict", failure.Message);
    }

    [Fact]
    public void PostgreSqlFiltersAndPagesBeforeMaterializingQuestionContent()
    {
        using var db = OfflineDatabase();
        var handler = new ListQuestionsQueryHandler(db);
        var sql = handler.Build(new("CAFÉ", "Work", true, 10, 20)).ToQueryString();
        Assert.Contains("pg_unicode_fast", sql);
        Assert.Contains("ILIKE", sql);
        Assert.Contains("ESCAPE '!'", sql);
        Assert.Contains("EXISTS", sql);
        Assert.Contains("question_tags", sql);
        Assert.Contains("position", sql);
        Assert.Contains("IS NULL", sql);
        Assert.Contains("ORDER BY", sql);
        Assert.Contains("LIMIT", sql);
        Assert.Contains("OFFSET", sql);
    }

    [Fact]
    public void PostgreSqlGroupsTagsAndReturnsOnlyTheRequestedPageOfCounts()
    {
        using var db = OfflineDatabase();
        var handler = new ListTagsQueryHandler(db);
        var sql = handler.Build(new("fo_cus", 25, 25)).ToQueryString();
        Assert.Contains("question_tags", sql);
        Assert.Contains("JOIN knowledge.tags", sql);
        Assert.DoesNotContain("knowledge.questions", sql);
        Assert.Contains("GROUP BY", sql);
        Assert.Contains("ORDER BY", sql);
        Assert.Contains("LIMIT", sql);
        Assert.Contains("OFFSET", sql);
        Assert.DoesNotContain("answer", sql);
    }

    [Theory]
    [InlineData(-1, 50)]
    [InlineData(0, 0)]
    [InlineData(0, 101)]
    public void BothQueriesRejectUnboundedOrNegativePages(int offset, int limit)
    {
        using var db = OfflineDatabase();
        var questions = new ListQuestionsQueryHandler(db);
        var tags = new ListTagsQueryHandler(db);
        Invalid(() => questions.Build(new(null, null, false, offset, limit)));
        Invalid(() => tags.Build(new(null, offset, limit)));
    }

    [Fact]
    public void BothQueriesRejectInvalidFilters()
    {
        using var db = OfflineDatabase();
        var questions = new ListQuestionsQueryHandler(db);
        var tags = new ListTagsQueryHandler(db);
        Invalid(() => questions.Build(new(new string('x', 101), null, false, 0, 25)));
        Invalid(() => questions.Build(new(null, "work?", false, 0, 25)));
        Invalid(() => questions.Build(new("bad\0input", null, false, 0, 25)));
        Invalid(() => tags.Build(new(new string('x', 49), 0, 25)));
        Invalid(() => tags.Build(new("bad\0input", 0, 25)));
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
