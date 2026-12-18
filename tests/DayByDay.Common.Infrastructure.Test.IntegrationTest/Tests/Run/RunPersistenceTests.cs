using System.Linq.Expressions;
using DayByDay.Automation.Business.Run.Queries.GetRunList;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Run;

public sealed class RunPersistenceTests
{
    [Fact]
    public void EachRunAndEachScheduledOccurrenceHaveIndependentUniquenessConstraints()
    {
        using var db = new AutomationDbContext(
            new DbContextOptionsBuilder<AutomationDbContext>()
                .UseNpgsql(AutomationDbContext.ConfigurePostgres)
                .Options
        );
        var model = db.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var runs = model.FindTable("runs", "automation")!;

        Assert.Equal("id", Assert.Single(runs.PrimaryKey!.Columns).Name);
        var occurrence = Assert.Single(runs.UniqueConstraints, key =>
            key.Name == "runs_routine_id_scheduled_utc_key"
        );
        Assert.Equal(
            new[] { "routine_id", "scheduled_utc" },
            occurrence.Columns.Select(column => column.Name)
        );
        var routine = Assert.Single(runs.ForeignKeyConstraints);
        Assert.Same(model.FindTable("routines", "automation"), routine.PrincipalTable);
        Assert.Equal(ReferentialAction.NoAction, routine.OnDeleteAction);

        var page = Assert.Single(runs.Indexes, index => index.Name == "run_page");
        Assert.Equal(new[] { "scheduled_utc", "id" }, page.Columns.Select(column => column.Name));
        Assert.Equal(new[] { true, false }, page.IsDescending!.ToArray());
        var pending = Assert.Single(runs.Indexes, index => index.Name == "pending_runs");
        Assert.Equal(new[] { "status", "scheduled_utc" }, pending.Columns.Select(column => column.Name));
    }

    [Fact]
    public async Task RunHistoryProjectsOutTheProtectedTicketBeforeReadingRows()
    {
        await using var db = new AutomationDbContext(
            new DbContextOptionsBuilder<AutomationDbContext>()
                .UseNpgsql(AutomationDbContext.ConfigurePostgres)
                .AddInterceptors(new CaptureProjection())
                .Options
        );
        using var vault = new Vault(TimeProvider.System);
        var handler = new RunsGetRunListQueryHandler(db, vault);

        var projection = await Assert.ThrowsAsync<ProjectionCapturedException>(() =>
            handler.Handle(new(), default)
        );

        Assert.Equal(
            new[] { "Id", "RoutineId", "ScheduledUtc", "FinishedUtc", "Status", "Result" },
            projection.Fields
        );
    }

    // Stop EF before a database connection is needed, using the real handler's projected row type.
    private sealed class CaptureProjection : IQueryExpressionInterceptor
    {
        public Expression QueryCompilationStarting(Expression query, QueryExpressionEventData eventData) =>
            throw new ProjectionCapturedException(query.Type.GetGenericArguments().Single());
    }

    private sealed class ProjectionCapturedException(Type projection) : Exception
    {
        public string[] Fields { get; } =
            projection.GetProperties().Select(property => property.Name).ToArray();
    }
}
