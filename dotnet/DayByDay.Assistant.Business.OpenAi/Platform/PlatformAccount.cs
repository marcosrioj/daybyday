using System.Text.RegularExpressions;
using DayByDay.Assistant.Business.OpenAi.Storage;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Dtos.OpenAi;

namespace DayByDay.Assistant.Business.OpenAi.Platform;

// An OpenAI Platform API key billed to the owner's API account. Only its last four characters are shown.
internal sealed partial class PlatformAccount(IOpenAiStore store)
{
    [GeneratedRegex(@"\Ask-[A-Za-z0-9_-]{20,300}\z")]
    private static partial Regex Shape();

    public static bool Valid(string? key) => key != null && Shape().IsMatch(key);

    public PlatformStatusDto Status()
    {
        PlatformProfile? profile;
        try
        {
            profile = store.Read<PlatformProfile>(PlatformProfile.FileName);
        }
        catch (ApiErrorException)
        {
            // An unreadable key file must not prevent opening Settings.
            return new PlatformStatusDto(false, null, null, null, null);
        }
        var connected = Valid(profile?.Key);
        return new PlatformStatusDto(
            connected,
            connected ? profile!.Key![^4..] : null,
            profile?.Model,
            profile?.Effort,
            connected ? profile!.SavedUtc : null
        );
    }

    public PlatformProfile? Current() => store.Read<PlatformProfile>(PlatformProfile.FileName);

    public PlatformProfile Profile() =>
        Current() is { } profile && Valid(profile.Key)
            ? profile
            : throw new ApiErrorException("openai_key_required");

    public void Save(PlatformProfile profile) => store.Write(PlatformProfile.FileName, profile);

    // Keep the chosen model so a replacement key can be used without choosing it again.
    public bool Remove()
    {
        if (Current() is not { Key: not null } profile)
        {
            return true;
        }
        Save(profile with { Key = null, SavedUtc = null });
        return true;
    }
}
