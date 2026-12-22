using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Storage;

// What every IObjectStore promises, so a provider can be swapped without a change in behaviour. The in-memory store runs
// it always. The S3 store runs it against a real endpoint when one is configured, for example the MinIO of the
// installation started by hand on a disposable folder.
public static class ObjectStoreContract
{
    // Each test works under a prefix of its own, because a real bucket outlives the test.
    private static string Area() => "contract/" + Guid.NewGuid().ToString("N") + "/";

    public static async Task ABodyComesBackExactlyAndAWriteReplacesTheWholeObject(IObjectStore store)
    {
        var key = Area() + "one";
        Assert.Null(await store.Get(key, default));
        Assert.False(await store.Exists(key, default));
        await store.Put(key, new byte[] { 1, 2, 3, 0, 255 }, "application/octet-stream", default);
        Assert.Equal(new byte[] { 1, 2, 3, 0, 255 }, await store.Get(key, default));
        Assert.True(await store.Exists(key, default));
        await store.Put(key, new byte[] { 9 }, null, default);
        Assert.Equal(new byte[] { 9 }, await store.Get(key, default));
        // An empty body is a real object.
        await store.Put(Area() + "empty", ReadOnlyMemory<byte>.Empty, null, default);
    }

    public static async Task ABigBodyAndEveryByteValueSurvive(IObjectStore store)
    {
        var key = Area() + "big";
        var body = new byte[12 * 1024 * 1024 + 7];
        new Random(1234).NextBytes(body);
        await store.Put(key, body, "application/octet-stream", default);
        var read = await store.Get(key, default);
        Assert.True(body.AsSpan().SequenceEqual(read));
        Assert.Equal(
            body.Length,
            (await store.List(key[..(key.LastIndexOf('/') + 1)], default)).Single().Size
        );
    }

    public static async Task DeletingAMissingObjectIsNotAnError(IObjectStore store)
    {
        var key = Area() + "gone";
        await store.Delete(key, default);
        await store.Put(key, new byte[] { 1 }, null, default);
        await store.Delete(key, default);
        Assert.False(await store.Exists(key, default));
        Assert.Null(await store.Get(key, default));
    }

    public static async Task AListHoldsOnlyItsPrefixInKeyOrderAndDeletingAPrefixLeavesTheRest(
        IObjectStore store
    )
    {
        var area = Area();
        foreach (var name in new[] { "b/two", "a/one", "b/one", "c" })
        {
            await store.Put(area + name, System.Text.Encoding.UTF8.GetBytes(name), null, default);
        }
        // A sibling whose name only starts the same way is not under the prefix.
        await store.Put(area.TrimEnd('/') + "-sibling", new byte[] { 1 }, null, default);

        var all = await store.List(area, default);
        Assert.Equal(
            new[] { "a/one", "b/one", "b/two", "c" }.Select(name => area + name),
            all.Select(item => item.Key)
        );
        Assert.Equal(new[] { 5L, 5L, 5L, 1L }, all.Select(item => item.Size));
        Assert.All(all, item => Assert.True(item.ModifiedUtc > DateTimeOffset.UtcNow.AddHours(-1)));
        Assert.Equal(2, (await store.List(area + "b/", default)).Length);

        Assert.Equal(2, await store.DeletePrefix(area + "b/", default));
        Assert.Equal(0, await store.DeletePrefix(area + "b/", default));
        Assert.Equal(2, (await store.List(area, default)).Length);
        Assert.True(await store.Exists(area.TrimEnd('/') + "-sibling", default));
        Assert.Equal(2, await store.DeletePrefix(area, default));
        await store.Delete(area.TrimEnd('/') + "-sibling", default);
    }

    public static async Task AListLongerThanOnePageIsReturnedWhole(IObjectStore store)
    {
        var area = Area();
        using var limit = new SemaphoreSlim(16);
        await Task.WhenAll(
            Enumerable
                .Range(0, 1_030)
                .Select(async number =>
                {
                    await limit.WaitAsync();
                    try
                    {
                        await store.Put($"{area}{number:D5}", new byte[] { 1 }, null, default);
                    }
                    finally
                    {
                        limit.Release();
                    }
                })
        );
        var all = await store.List(area, default);
        Assert.Equal(1_030, all.Length);
        Assert.Equal(
            Enumerable.Range(0, 1_030).Select(number => $"{area}{number:D5}"),
            all.Select(item => item.Key)
        );
        Assert.Equal(1_030, await store.DeletePrefix(area, default));
    }

    public static readonly string[] BadKeys =
    [
        "",
        "/leading",
        "trailing/",
        "a//b",
        "a/../b",
        "./a",
        "has space",
        "ünï",
        "a?b",
    ];

    public static async Task AKeyThatIsNotRelativeAndPlainIsRefusedBeforeItReachesTheProvider(
        IObjectStore store,
        string key
    )
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            store.Put(key, new byte[] { 1 }, null, default)
        );
        Assert.Equal("storage_key_invalid", error.Message);
        await Assert.ThrowsAsync<ApiErrorException>(() => store.Get(key, default));
        await Assert.ThrowsAsync<ApiErrorException>(() => store.Delete(key, default));
        await Assert.ThrowsAsync<ApiErrorException>(() => store.List(key + "/", default));
    }

    public static async Task TheStatusNamesTheProviderAndWhetherItAnswers(IObjectStore store)
    {
        var status = await store.Status(default);
        Assert.True(status.Reachable);
        Assert.Null(status.Problem);
        Assert.False(string.IsNullOrEmpty(status.Provider));
        Assert.False(string.IsNullOrEmpty(status.Bucket));
        // Nothing that opens the store ever shows in the status.
        Assert.DoesNotContain(
            "secret",
            status.Location + status.Bucket + status.Provider,
            StringComparison.OrdinalIgnoreCase
        );
    }
}
