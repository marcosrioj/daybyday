using DayByDay.Models.Planning.Dtos.GoogleTask;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// Past 5,000 tasks the list the web app loads and the change feed used to refuse with invalid_page.
[Collection("planning")]
public sealed class LargeTaskListTests(PlanningDatabase database)
{
    private const int Count = 5_200;

    [PlanningFact]
    public async Task TheListAndTheChangeFeedHoldMoreThanFiveThousandTasks()
    {
        using var h = new PlanningHarness(database.Source!, now: new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
        var since = h.Clock.Now.AddMinutes(-1);
        var day = new DateOnly(2026, 12, 21);
        var drafts = Enumerable
            .Range(0, Count)
            .Select(index => new GoogleTaskBatchCreateItemDto(
                new("@default", "Task " + index, "", day.AddDays(index % 30), false)
            ));
        foreach (var chunk in drafts.Chunk(100))
        {
            await h.Tasks.CreateBatch(chunk, CancellationToken.None);
        }

        var list = await h.Tasks.List(CancellationToken.None);
        Assert.True(list.Connected);
        Assert.Equal(Count, list.Tasks.Length);
        Assert.Equal(Count, list.Tasks.Select(task => task.Id).Distinct().Count());

        var feed = await h.Tasks.Changes(since, CancellationToken.None);
        Assert.Equal(Count, feed.Changes.Length);
    }
}
