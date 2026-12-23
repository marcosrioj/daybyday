using DayByDay.Security.Common.Domain;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

// The users' private documents in memory, in place of security.user_documents. A test that needs the stored text
// reads it back with Read, as the production store would.
public sealed class MemoryDocuments : IUserDocuments
{
    private readonly Dictionary<(Guid, string), string> items = [];
    private readonly Lock gate = new();

    public string? Read(Guid userId, string name)
    {
        lock (gate)
        {
            return items.GetValueOrDefault((userId, name));
        }
    }

    public void Write(Guid userId, string name, string content)
    {
        lock (gate)
        {
            items[(userId, name)] = content;
        }
    }

    public bool Delete(Guid userId, string name)
    {
        lock (gate)
        {
            return items.Remove((userId, name));
        }
    }

    public void DeleteAll(Guid userId)
    {
        lock (gate)
        {
            foreach (var key in items.Keys.Where(key => key.Item1 == userId).ToArray())
            {
                items.Remove(key);
            }
        }
    }

    public int Count
    {
        get
        {
            lock (gate)
            {
                return items.Count;
            }
        }
    }
}
