using System.Collections.Concurrent;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.OpenAi;

// A vault that keeps documents in memory, for tests that do not need a database. It can be told to fail, to check
// that a member's files stay where they are when the vault cannot take them.
internal sealed class MemoryKeyVault : IOpenAiKeyVault
{
    private readonly ConcurrentDictionary<Guid, byte[]> rows = new();

    public bool FailWrites { get; set; }
    public bool FailReads { get; set; }

    public byte[]? Read(Guid userId) =>
        FailReads ? throw new ApiErrorException("openai_storage_unavailable", 503)
        : rows.TryGetValue(userId, out var document) ? document
        : null;

    public void Write(Guid userId, byte[] document)
    {
        if (FailWrites)
        {
            throw new ApiErrorException("openai_storage_unavailable", 503);
        }
        rows[userId] = document;
    }

    public bool Remove(Guid userId) => rows.TryRemove(userId, out _);

    public bool Has(Guid userId) => rows.ContainsKey(userId);
}
