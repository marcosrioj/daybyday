namespace DayByDay.Models.Operations.Dtos.Backup;

// Limit is how many archives this user may keep. When ReplacesOldest is true (a member), a restore at the limit deletes
// the user's oldest other archive to make room for its safety copy. The owner never loses an archive that way.
public sealed record BackupPageDto(
    BackupDto[] Items,
    bool HasMore,
    int Total,
    int Limit = 100,
    bool ReplacesOldest = false
);
