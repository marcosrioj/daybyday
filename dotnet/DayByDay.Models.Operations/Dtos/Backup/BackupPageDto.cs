namespace DayByDay.Models.Operations.Dtos.Backup;

// Limit is how many archives a user may keep. A restore at the limit deletes the oldest other archive to make room for
// its safety copy.
public sealed record BackupPageDto(BackupDto[] Items, bool HasMore, int Total, int Limit = 100);
