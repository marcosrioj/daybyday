namespace DayByDay.Models.Security.Dtos.Admin;

// Where the files live and whether the store answers. Provider is S3 or none. Location is a host or a region and never
// carries a key. Problem is a short code when the store does not answer.
public sealed record StorageDto(
    string Provider,
    string Location,
    string Bucket,
    bool Configured,
    bool Reachable,
    string? Problem,
    StorageAreaDto[] Areas
);
