using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Storage;

public sealed class MemoryObjectStoreTests
{
    private static IObjectStore Create() => new MemoryObjectStore();

    [Fact]
    public Task ABodyComesBackExactlyAndAWriteReplacesTheWholeObject() =>
        ObjectStoreContract.ABodyComesBackExactlyAndAWriteReplacesTheWholeObject(Create());

    [Fact]
    public Task ABigBodyAndEveryByteValueSurvive() =>
        ObjectStoreContract.ABigBodyAndEveryByteValueSurvive(Create());

    [Fact]
    public Task DeletingAMissingObjectIsNotAnError() =>
        ObjectStoreContract.DeletingAMissingObjectIsNotAnError(Create());

    [Fact]
    public Task AListHoldsOnlyItsPrefixInKeyOrderAndDeletingAPrefixLeavesTheRest() =>
        ObjectStoreContract.AListHoldsOnlyItsPrefixInKeyOrderAndDeletingAPrefixLeavesTheRest(Create());

    [Fact]
    public Task AListLongerThanOnePageIsReturnedWhole() =>
        ObjectStoreContract.AListLongerThanOnePageIsReturnedWhole(Create());

    [Fact]
    public Task TheStatusNamesTheProviderAndWhetherItAnswers() =>
        ObjectStoreContract.TheStatusNamesTheProviderAndWhetherItAnswers(Create());

    [Fact]
    public async Task AKeyThatIsNotRelativeAndPlainIsRefusedBeforeItReachesTheProvider()
    {
        foreach (var key in ObjectStoreContract.BadKeys)
        {
            await ObjectStoreContract.AKeyThatIsNotRelativeAndPlainIsRefusedBeforeItReachesTheProvider(
                Create(),
                key
            );
        }
    }

    [Fact]
    public async Task AStoreThatIsDownAnswersStorageUnavailableAndThenRecovers()
    {
        var store = new MemoryObjectStore();
        await store.Put("a/b", new byte[] { 1 }, null, default);
        store.Down = true;
        foreach (
            var call in new Func<Task>[]
            {
                () => store.Put("a/c", new byte[] { 1 }, null, default),
                () => store.Get("a/b", default),
                () => store.Exists("a/b", default),
                () => store.Delete("a/b", default),
                () => store.List("a/", default),
                () => store.DeletePrefix("a/", default),
            }
        )
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(call);
            Assert.Equal(("storage_unavailable", 503), (error.Message, error.Status));
        }
        Assert.False((await store.Status(default)).Reachable);
        store.Down = false;
        Assert.Equal(new byte[] { 1 }, await store.Get("a/b", default));
    }

    [Fact]
    public async Task WhenNoKeysAreConfiguredEveryFileOperationSaysStorageIsUnavailable()
    {
        var store = new UnavailableObjectStore();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => store.Get("a/b", default));
        Assert.Equal(("storage_unavailable", 503), (error.Message, error.Status));
        var status = await store.Status(default);
        Assert.Equal(("none", false, "not_configured"), (status.Provider, status.Reachable, status.Problem));
    }
}
