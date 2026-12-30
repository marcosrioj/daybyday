using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Sms.Persistence;

// The identity of this installation, from its environment. A database that was copied or restored into another one carries
// the identity of the first, and then nothing is sent until an admin releases it.
internal sealed class SmsInstallation(string? name)
{
    public static SmsInstallation FromEnvironment() =>
        new(Environment.GetEnvironmentVariable("ENV_INSTALLATION"));

    public bool Known => !string.IsNullOrWhiteSpace(name);

    // An installation without a name has the same one after a restore, so live mode asks for a name.
    public string Identity(ILookupDigest digest) =>
        digest.Of(Known ? name!.Trim() : "unnamed", "sms.installation");
}
