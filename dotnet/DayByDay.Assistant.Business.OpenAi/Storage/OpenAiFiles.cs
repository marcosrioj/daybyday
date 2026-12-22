using System.Collections.Concurrent;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Assistant.Business.OpenAi.Storage;

// The owner's OpenAI files stay in the configured folder. A member's key and model choice are one encrypted row in
// the Security database, apart from the owner's and from every other member's. A member who still has the earlier
// private folder under users/<id> is moved into the vault by their first read (see MemberStore).
internal sealed class OpenAiFiles(string? root, IOpenAiKeyVault? vault = null)
{
    private readonly PrivateFile owner = new(root);
    private readonly ConcurrentDictionary<Guid, MemberStore> members = new();

    public PrivateFile Owner => owner;

    public IOpenAiStore For(Guid userId) =>
        UserRoles.IsOwner(userId)
            ? owner
            : members.GetOrAdd(userId, id => new MemberStore(id, vault, new PrivateFile(Legacy(id))));

    // Removes the member's row and any file from before the vault. The owner's files are never removed here.
    public void Remove(Guid userId)
    {
        if (UserRoles.IsOwner(userId))
        {
            return;
        }
        members.TryRemove(userId, out _);
        var store = new MemberStore(userId, vault, new PrivateFile(Legacy(userId)));
        store.Remove();
        if (Legacy(userId) is { } path && Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }
    }

    // The folder an earlier version kept for the member. Nothing creates it any more.
    private string? Legacy(Guid userId) =>
        OperatingSystem.IsWindows() || string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root)
            ? null
            : Path.Combine(root, "users", userId.ToString("N"));
}
