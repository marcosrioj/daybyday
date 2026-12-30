using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Email.Compose;

// The files of an email that the mailbox does not have yet, in one sealed object. They are stored before the row that names
// them and deleted after it stops doing so, so a row never names a missing one. A failure in between leaves an object that
// the storage check in Admin finds.
internal sealed class EmailParcels(IObjectStore store)
{
    public const string Area = "messages/";
    private const string Field = "messages.email.files";
    private const string Type = "application/octet-stream";

    public static string Folder(Guid user) => $"{Area}{user:N}/";

    // The caller saves the row. Without files there is nothing to store.
    public async Task Put(
        UserKey key,
        EmailEntry row,
        IReadOnlyList<EmailRules.Attachment> files,
        CancellationToken ct
    )
    {
        if (files.Count == 0)
        {
            (row.ContentKey, row.ContentDigest, row.ContentSecret) = (null, null, null);
            return;
        }
        var content = JsonSerializer.SerializeToUtf8Bytes(files);
        var secret = RandomNumberGenerator.GetBytes(UserKey.Size);
        var name = $"{Folder(row.UserId)}{Guid.CreateVersion7():N}";
        await store.Put(name, new UserKey(row.UserId, secret).Seal(content, row.Id, Field), Type, ct);
        row.ContentKey = name;
        row.ContentDigest = Digest(content);
        row.ContentSecret = key.SealSecret(row.Id, secret);
    }

    // Exactly what was stored, or an error. An email never goes out without one of its files.
    public async Task<EmailRules.Attachment[]> Open(UserKey key, EmailEntry row, CancellationToken ct)
    {
        if (row.ContentKey == null)
        {
            return [];
        }
        var payload = await store.Get(row.ContentKey, ct)
            ?? throw new ApiErrorException("email_file_missing", 409);
        var content = new UserKey(row.UserId, key.OpenSecret(row.Id, row.ContentSecret!)).Open(
            payload,
            row.Id,
            Field
        );
        return Digest(content) == row.ContentDigest
            ? JsonSerializer.Deserialize<EmailRules.Attachment[]>(content)!
            : throw new ApiErrorException("email_file_missing", 409);
    }

    // Name is what a saved row does not hold any more.
    public async Task Forget(string? name)
    {
        if (name == null)
        {
            return;
        }
        try
        {
            await store.Delete(name, CancellationToken.None);
        }
        catch (ApiErrorException)
        {
            // The store is unavailable. The object stays until somebody sweeps it.
        }
    }

    public Task<int> Clear(Guid user, CancellationToken ct) => store.DeletePrefix(Folder(user), ct);

    private static string Digest(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));
}
