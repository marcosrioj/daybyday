namespace DayByDay.Security.Common.Domain;

// A member's OpenAI Platform key and model choice, kept as one encrypted document in the Security database.
// The OpenAI module owns what the document says. The vault only seals it, so the module never sees the key file
// and the database never sees plaintext. The owner keeps the private files the OpenAI module always used.
public interface IOpenAiKeyVault
{
    // The decrypted document, or null when none is stored or the stored one cannot be opened, for example in a
    // PostgreSQL dump restored on a computer that does not hold the key. A member then enters their key again.
    // Throws openai_storage_unavailable (503) when the database or the key file cannot be used.
    byte[]? Read(Guid userId);

    // Replaces the document. Throws openai_storage_unavailable (503) when it cannot be stored.
    void Write(Guid userId, byte[] document);

    // Deletes the row. True when one existed.
    bool Remove(Guid userId);
}
