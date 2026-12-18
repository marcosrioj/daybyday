using DayByDay.Tools.Integrations;
using Xunit;

namespace DayByDay.Tools.Test.Integrations;

public sealed class ChatStoreTests
{
    [Fact]
    public async Task PrivateProfileSurvivesRestartWithoutKeepingGrant()
    {
        var home = Directory.CreateTempSubdirectory();
        try
        {
            Guid id;
            using (var first = new ChatStore(home.FullName))
            {
                var state = await first.OpenAsync();
                id = state.HostId;
                state.Client = "test-sentinel-issued";
                state.Subject = "test-sentinel-subject";
                state.Last = new(
                    Guid.NewGuid(),
                    state.Client,
                    state.Subject,
                    "sample",
                    "high",
                    1,
                    DateTimeOffset.UtcNow,
                    "outcome_unknown"
                );
                await first.SaveAsync(state);
            }
            using var reopened = new ChatStore(home.FullName);
            var file = new FileInfo(Path.Combine(home.FullName, "providers", "registration.json"));
            Assert.Contains("test-sentinel", await File.ReadAllTextAsync(file.FullName));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, file.UnixFileMode);
            var restored = await reopened.OpenAsync();
            Assert.Equal(id, restored.HostId);
            Assert.Equal("outcome_unknown", restored.Last?.State);
        }
        finally
        {
            home.Delete(true);
        }
    }
}
