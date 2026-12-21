using System.Collections.Concurrent;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Assistant.Business.OpenAi.Storage;

// The owner's OpenAI files stay in the configured folder. Each member keeps a private folder of their own inside it,
// so a member's key and model never mix with the owner's or with another member's.
internal sealed class OpenAiFiles(string? root)
{
    private const UnixFileMode Private =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private readonly PrivateFile owner = new(root);
    private readonly ConcurrentDictionary<Guid, PrivateFile> members = new();

    public PrivateFile Owner => owner;

    public PrivateFile For(Guid userId)
    {
        if (UserRoles.IsOwner(userId))
        {
            return owner;
        }
        if (members.TryGetValue(userId, out var known))
        {
            return known;
        }
        // Nowhere safe to keep the files means every read and write reports the store as unavailable.
        if (Folder(userId) is not { } folder)
        {
            return new PrivateFile(null);
        }
        return members.GetOrAdd(userId, _ => new PrivateFile(folder));
    }

    public void Remove(Guid userId)
    {
        if (UserRoles.IsOwner(userId) || string.IsNullOrEmpty(root))
        {
            return;
        }
        members.TryRemove(userId, out _);
        var path = Path.Combine(root, "users", userId.ToString("N"));
        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }
    }

    private string? Folder(Guid userId)
    {
        if (
            OperatingSystem.IsWindows()
            || string.IsNullOrEmpty(root)
            || !Path.IsPathFullyQualified(root)
            || !Directory.Exists(root)
        )
        {
            return null;
        }
        var path = Path.Combine(root, "users", userId.ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "users"), Private);
            Directory.CreateDirectory(path, Private);
            return path;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
