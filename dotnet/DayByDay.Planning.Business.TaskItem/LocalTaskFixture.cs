using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Planning.Business.TaskItem;

// The disposable native test harness still exercises encrypted records, migrations and recovery.
// Neither a production installation nor a development checkout alone can enable these endpoints.
public static class LocalTaskFixture
{
    public static bool Enabled { get; } = IsDisposableCluster();

    private static bool IsDisposableCluster()
    {
        var root = Environment.GetEnvironmentVariable("tmp");
        return Environment.GetEnvironmentVariable("DAY_TEST_LOCAL_TASKS") == "1"
            && Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") != "true"
            && Environment.GetEnvironmentVariable("PGHOST") == "127.0.0.1"
            && Environment.GetEnvironmentVariable("PGPORT") == "55439"
            && Environment.GetEnvironmentVariable("PGDATABASE") is "daybyday" or "daybyday_test"
            && root != null
            && root.StartsWith("/tmp/day test.", StringComparison.Ordinal)
            && Path.GetDirectoryName(root) == "/tmp"
            && Environment.GetEnvironmentVariable("DAY_CONFIG") == Path.Combine(root, "app")
            && File.Exists(Path.Combine(root, "data", "postmaster.pid"));
    }

    internal static void RequireEnabled()
    {
        if (!Enabled)
        {
            throw new ApiErrorException("not_found", 404);
        }
    }
}
