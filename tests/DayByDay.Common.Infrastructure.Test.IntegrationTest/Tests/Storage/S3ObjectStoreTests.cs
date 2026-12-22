using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.S3;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Storage;

// Runs only when DAY_TEST_S3_ENDPOINT, DAY_TEST_S3_ACCESS_KEY and DAY_TEST_S3_SECRET_KEY name a disposable S3-compatible
// service, for example the MinIO image of this installation started by hand on a temporary folder. The tests create their
// own bucket and write only under their own prefixes.
public sealed class S3ObjectStoreTests
{
    private static readonly string? Endpoint = Environment.GetEnvironmentVariable("DAY_TEST_S3_ENDPOINT");
    private static readonly string Bucket = "day-test-" + Guid.NewGuid().ToString("N")[..12];

    public sealed class S3FactAttribute : FactAttribute
    {
        public S3FactAttribute()
        {
            if (Endpoint is not { Length: > 0 })
            {
                Skip = "Needs DAY_TEST_S3_ENDPOINT, DAY_TEST_S3_ACCESS_KEY and DAY_TEST_S3_SECRET_KEY.";
            }
        }
    }

    private static StorageOptions Options(string? secret = null, string? endpoint = null) =>
        new(
            endpoint ?? Endpoint,
            Bucket,
            "us-east-1",
            Environment.GetEnvironmentVariable("DAY_TEST_S3_ACCESS_KEY"),
            secret ?? Environment.GetEnvironmentVariable("DAY_TEST_S3_SECRET_KEY"),
            true
        );

    private static IObjectStore Create() => new S3ObjectStore(Options());

    [S3Fact]
    public Task ABodyComesBackExactlyAndAWriteReplacesTheWholeObject() =>
        ObjectStoreContract.ABodyComesBackExactlyAndAWriteReplacesTheWholeObject(Create());

    [S3Fact]
    public Task ABigBodyAndEveryByteValueSurvive() =>
        ObjectStoreContract.ABigBodyAndEveryByteValueSurvive(Create());

    [S3Fact]
    public Task DeletingAMissingObjectIsNotAnError() =>
        ObjectStoreContract.DeletingAMissingObjectIsNotAnError(Create());

    [S3Fact]
    public Task AListHoldsOnlyItsPrefixInKeyOrderAndDeletingAPrefixLeavesTheRest() =>
        ObjectStoreContract.AListHoldsOnlyItsPrefixInKeyOrderAndDeletingAPrefixLeavesTheRest(Create());

    [S3Fact]
    public Task AListLongerThanOnePageIsReturnedWhole() =>
        ObjectStoreContract.AListLongerThanOnePageIsReturnedWhole(Create());

    [S3Fact]
    public Task TheStatusNamesTheProviderAndWhetherItAnswers() =>
        ObjectStoreContract.TheStatusNamesTheProviderAndWhetherItAnswers(Create());

    [S3Fact]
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

    [S3Fact]
    public async Task TheBucketIsCreatedOnFirstUseAndAWrongSecretIsReportedWithoutLeakingAnything()
    {
        var wrong = new S3ObjectStore(Options(secret: "not-the-secret-0123456789abcdef0123"));
        var status = await wrong.Status(default);
        Assert.False(status.Reachable);
        Assert.Equal("unreachable", status.Problem);
        Assert.DoesNotContain(
            "not-the-secret",
            status.Location + status.Bucket + status.Provider + status.Problem
        );
        var denied = await Assert.ThrowsAsync<ApiErrorException>(() => wrong.Get("a/b", default));
        Assert.Equal(("storage_unavailable", 503), (denied.Message, denied.Status));
        Assert.DoesNotContain("not-the-secret", denied.Message);

        var good = new S3ObjectStore(Options());
        Assert.True((await good.Status(default)).Reachable);
    }

    [S3Fact]
    public async Task AnEndpointThatDoesNotAnswerIsStorageUnavailableNotAnUnhandledError()
    {
        var closed = new S3ObjectStore(Options(endpoint: "http://127.0.0.1:1"));
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            closed.Put("a/b", new byte[] { 1 }, null, default)
        );
        Assert.Equal(("storage_unavailable", 503), (error.Message, error.Status));
        Assert.False((await closed.Status(default)).Reachable);
    }

    [S3Fact]
    public async Task PrivateFilesWriteThroughAndNewIsExact()
    {
        var files = new ObjectPrivateFiles(Create());
        var key = "contract/private-" + Guid.NewGuid().ToString("N");
        Assert.Null(files.Read(key));
        Assert.True(files.WriteNew(key, [1, 2]));
        Assert.False(files.WriteNew(key, [3]));
        Assert.Equal(new byte[] { 1, 2 }, files.Read(key));
        files.Write(key, [4]);
        Assert.Equal(new byte[] { 4 }, new ObjectPrivateFiles(Create()).Read(key));
        Assert.True(files.Delete(key));
        Assert.False(files.Delete(key));
        Assert.False(files.Exists(key));
    }
}
