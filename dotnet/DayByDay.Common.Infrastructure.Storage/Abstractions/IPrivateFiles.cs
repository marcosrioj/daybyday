namespace DayByDay.Common.Infrastructure.Storage.Abstractions;

// The small private documents of the installation: sign-in grants, mail state, assistant keys and the MCP key. They are
// read often and written rarely, so reads come from a short-lived cache that every write keeps current. The application
// runs as one process, so no other writer can make the cache stale. A failed read or write throws storage_unavailable.
public interface IPrivateFiles
{
    byte[]? Read(string key);

    void Write(string key, byte[] content);

    // Creates the document only when it does not exist yet. Returns false when it did.
    bool WriteNew(string key, byte[] content);

    // Returns false when there was nothing to delete.
    bool Delete(string key);

    bool Exists(string key);

    // The keys under the prefix, in order. The prefix ends with a slash.
    string[] List(string prefix);

    void DeletePrefix(string prefix);
}
