using System.Runtime.CompilerServices;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest;

// The host reads its settings from environment variables, so a test that builds the real host needs the ones a host
// cannot start without. This is a fixed synthetic vault key. A real host gets a random one from the installer.
internal static class TestEnvironment
{
    [ModuleInitializer]
    internal static void Configure()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ENV_VAULT_KEY")))
        {
            Environment.SetEnvironmentVariable("ENV_VAULT_KEY", Convert.ToBase64String(new byte[32]));
        }
    }
}
