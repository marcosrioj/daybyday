using System.Net;
using System.Net.Http.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Planning.Business.TaskItem.Service;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;

public sealed class GoogleTaskBatchTests
{
    private sealed class Credentials : IGoogleCalendarCredentials
    {
        public ValueTask<string?> GetAccessToken(CancellationToken ct) =>
            ValueTask.FromResult<string?>("fixture");
    }

    // A stateful Google: each task has an etag, a PATCH needs the current one and assigns the next.
    private sealed class Google : HttpMessageHandler, IHttpClientFactory
    {
        public Dictionary<string, string> Etags { get; } = [];
        public int Patches { get; private set; }
        public int Posts { get; private set; }

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            var parts = request.RequestUri!.AbsolutePath.Split('/');
            if (request.Method == HttpMethod.Post)
            {
                return Reply(new { id = "created-" + ++Posts });
            }
            var id = parts[^1];
            if (!Etags.TryGetValue(id, out var etag))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }
            if (request.Method == HttpMethod.Get)
            {
                return Reply(
                    new
                    {
                        id,
                        etag,
                        title = "Old",
                        notes = "",
                        status = "needsAction",
                    }
                );
            }
            Patches++;
            if (request.Headers.IfMatch.Single().Tag != $"\"{etag}\"")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.PreconditionFailed));
            }
            Etags[id] = etag + "+";
            return Reply(new { id, etag = Etags[id] });
        }

        private static Task<HttpResponseMessage> Reply(object body) =>
            Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) }
            );
    }

    private static ServiceProvider Services(Google http) =>
        new ServiceCollection()
            .AddTaskItemBusiness()
            .AddSingleton<IGoogleCalendarCredentials>(new Credentials())
            .AddSingleton<IChangeLog>(new PlanningChangeLog())
            .AddSingleton<IHttpClientFactory>(http)
            .BuildServiceProvider();

    private static GoogleTaskUpdateRequestDto Edit(string etag) =>
        new(etag, "list", "New", "Text", null, false);

    [Fact]
    public async Task OneHundredUpdatesReturnTheNewEtagsAndAStaleEtagFailsOnlyItsOwnItem()
    {
        var http = new Google();
        for (var index = 0; index < 100; index++)
        {
            http.Etags["t" + index] = "v" + index;
        }
        await using var services = Services(http);
        var items = Enumerable
            .Range(0, 100)
            .Select(index => new GoogleTaskBatchUpdateItemDto(
                "t" + index,
                Edit(index == 7 ? "old" : "v" + index)
            ))
            .ToArray();

        var results = await services.GetRequiredService<GoogleTasksService>().UpdateBatch(items, default);

        Assert.Equal(100, results.Length);
        Assert.Equal(Enumerable.Range(0, 100), results.Select(result => result.Index));
        Assert.Equal(items.Select(item => item.Id), results.Select(result => result.Id));
        Assert.Equal(99, results.Count(result => result.Ok));
        Assert.Equal("v0+", results[0].Etag);
        Assert.Null(results[0].Error);
        var failed = Assert.Single(results, result => !result.Ok);
        Assert.Equal(7, failed.Index);
        Assert.Equal("ETAG_CONFLICT", failed.Error!.Code);
        Assert.Null(failed.Etag);
        // The stale item never reached PATCH, so its record kept the original etag.
        Assert.Equal("v7", http.Etags["t7"]);
        Assert.Equal(99, http.Patches);
    }

    [Fact]
    public async Task ErrorsAreStructuredPerItemAndTheBatchContinues()
    {
        var http = new Google();
        http.Etags["t1"] = "v1";
        await using var services = Services(http);
        var results = await services
            .GetRequiredService<GoogleTasksService>()
            .UpdateBatch(
                [
                    new("missing", Edit("v1")),
                    new("mcp/1", Edit("v1")),
                    new("t1", null!),
                    new("t1", Edit("v1")),
                ],
                default
            );
        Assert.Equal(
            ["TASK_NOT_FOUND", "VALIDATION_ERROR", "VALIDATION_ERROR", null],
            results.Select(r => r.Error?.Code)
        );
        Assert.True(results[3].Ok);
        Assert.All(results.Where(r => !r.Ok), r => Assert.False(string.IsNullOrWhiteSpace(r.Error!.Message)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task ABatchNeedsBetweenOneAndOneHundredItems(int count)
    {
        await using var services = Services(new Google());
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.UpdateBatch(
                Enumerable.Repeat(new GoogleTaskBatchUpdateItemDto("t", Edit("v")), count).ToArray(),
                default
            )
        );
        Assert.Equal("invalid_batch", error.Message);
        Assert.Equal(100, error.Details!["max"]);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.CreateBatch(
                Enumerable
                    .Repeat(new GoogleTaskBatchCreateItemDto(new("list", "A", "", null, false)), count)
                    .ToArray(),
                default
            )
        );
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.UpdateBatch(null!, default));
    }

    [Fact]
    public async Task CreatesReturnTheNewIdsInOrderAndAnInvalidItemFailsAlone()
    {
        var http = new Google();
        await using var services = Services(http);
        var results = await services
            .GetRequiredService<GoogleTasksService>()
            .CreateBatch(
                [
                    new(new("list", "A", "", null, false)),
                    new(new("list", "B", "", null, false, "bad/parent")),
                    new(new("list", "C", "", null, false)),
                ],
                default
            );
        Assert.Equal(["created-1", null, "created-2"], results.Select(result => result.Id));
        Assert.Equal([true, false, true], results.Select(result => result.Ok));
        Assert.Equal("VALIDATION_ERROR", results[1].Error!.Code);
        Assert.Equal(2, http.Posts);
    }

    [Fact]
    public async Task CancellationStopsTheBatchInsteadOfBecomingAnItemError()
    {
        var http = new Google();
        http.Etags["t1"] = "v1";
        await using var services = Services(http);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            services
                .GetRequiredService<GoogleTasksService>()
                .UpdateBatch([new("t1", Edit("v1"))], cancelled.Token)
        );
    }

    [Fact]
    public async Task ADescriptionAboveTheLimitIsAStructuredErrorWithTheLimitAndTheActualLength()
    {
        var http = new Google();
        http.Etags["t1"] = "v1";
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();

        var create = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Create(new("list", "A", new string('x', 8193), null, false), default)
        );
        Assert.Equal("description_too_long", create.Message);
        Assert.Equal(8192, create.Details!["limit"]);
        Assert.Equal(8193, create.Details["actual"]);
        Assert.Equal("description", create.Details["field"]);
        Assert.Equal(0, http.Posts);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Update("t1", Edit("v1") with { Description = new string('x', 9000) }, default)
        );
        Assert.Equal(0, http.Patches);

        // Exactly the limit is accepted. In a batch only the long item fails, with the structured code.
        var results = await tasks.CreateBatch(
            [
                new(new("list", "A", new string('x', 8192), null, false)),
                new(new("list", "B", new string('x', 8193), null, false)),
            ],
            default
        );
        Assert.True(results[0].Ok);
        Assert.Equal("DESCRIPTION_TOO_LONG", results[1].Error!.Code);
        Assert.Equal(8192, results[1].Error!.Details!["limit"]);
        Assert.Equal(8193, results[1].Error!.Details!["actual"]);
    }
}
