namespace DayByDay.Security.Common.Domain;

// The small private JSON documents that belong to one user, such as the Gmail cursor and notifications or the owner's
// MCP key hash. They live in the database. Reads are fast and writes are rare, and the application is one process, so
// the callers keep their own lock around a read-modify-write. A failed read or write throws storage_unavailable (503).
public interface IUserDocuments
{
    // The document, or null when the user has none under this name.
    string? Read(Guid userId, string name);

    // Replaces the document, or creates it.
    void Write(Guid userId, string name, string content);

    // Returns false when there was nothing to delete.
    bool Delete(Guid userId, string name);

    // Every user's copy of one document, for work that finds a user by what the document says.
    (Guid UserId, string Content)[] All(string name);

    // Removes every document of one user.
    void DeleteAll(Guid userId);
}
