namespace DayByDay.Models.Planning.Dtos.Planner;

public sealed record AttachmentDto(
    string Id,
    string Kind,
    string OwnerId,
    string FileName,
    string ContentType,
    long SizeBytes,
    string Sha256,
    DateTimeOffset CreatedUtc
);
