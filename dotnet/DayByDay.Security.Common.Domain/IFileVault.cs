namespace DayByDay.Security.Common.Domain;

// Encrypts a file for the object store. Each file gets a random key of its own and carries it encrypted with the
// installation key, so a user who changes their key does not make DayByDay write every file again. A file is bound to its
// name in the store.
public interface IFileVault
{
    // Files from before this protection are plain, and Open does not take them.
    bool IsSealed(ReadOnlySpan<byte> file);

    byte[] Seal(ReadOnlySpan<byte> content, string name);

    // Throws encryption_unavailable (503) when the installation key, the name or the file is not the one it was sealed
    // with.
    byte[] Open(ReadOnlySpan<byte> file, string name);
}
