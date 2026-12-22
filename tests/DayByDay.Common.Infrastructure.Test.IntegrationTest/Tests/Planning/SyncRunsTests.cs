using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Sync;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// One run of one user's sync at a time, while different users run side by side.
[Collection("planning")]
public sealed class SyncRunsTests(PlanningDatabase database)
{
    private sealed class Credentials : IGoogleCalendarCredentials
    {
        public ValueTask<string?> GetAccessToken(CancellationToken ct) =>
            ValueTask.FromResult<string?>("fixture");
    }

    [Fact]
    public void OneUserHoldsOneRunAndAnotherUserIsNotHeldBackByIt()
    {
        var runs = new SyncRuns();
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        using var first = runs.TryEnter(alice);
        Assert.NotNull(first);
        Assert.Null(runs.TryEnter(alice));
        using var other = runs.TryEnter(bob);
        Assert.NotNull(other);

        first.Dispose();
        first.Dispose();
        using var again = runs.TryEnter(alice);
        Assert.NotNull(again);
        // Releasing twice never frees a run that someone else took since.
        Assert.Null(runs.TryEnter(alice));
    }

    [PlanningFact]
    public async Task ARunThatIsAlreadyGoingSkipsTheWorkerAndRefusesSyncNowUntilItEnds()
    {
        var google = new FakeGoogle();
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        google.BeforeRead = async () =>
        {
            entered.TrySetResult();
            await release.Task;
        };
        using var h = new PlanningHarness(database.Source!, configure: services =>
        {
            services.AddSingleton<IGoogleSync>(google);
            services.AddSingleton<IGoogleCalendarCredentials>(new Credentials());
        });
        var service = h.Get<IPlanningSyncService>();

        var running = service.Run(false, default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // The worker finds the user's run in progress and leaves the work to it.
        Assert.Null(await service.Run(true, default));
        // A run the user asked for is refused instead of queued behind it.
        var busy = await Assert.ThrowsAsync<ApiErrorException>(() => service.Run(false, default));
        Assert.Equal(("sync_busy", 409), (busy.Message, busy.Status));
        Assert.Equal(1, google.Reads);

        release.SetResult();
        Assert.True((await running)!.Connected);
        Assert.True((await service.Run(false, default))!.Connected);
    }
}
