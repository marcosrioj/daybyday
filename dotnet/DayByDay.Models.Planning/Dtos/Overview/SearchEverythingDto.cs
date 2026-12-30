namespace DayByDay.Models.Planning.Dtos.Overview;

// Hits are grouped by type. Skipped names requested types the caller may not read. Unavailable names types
// whose provider was disconnected or did not answer.
public sealed record SearchEverythingDto(
    string Query,
    SearchHitDto[] Tasks,
    SearchHitDto[] Events,
    SearchHitDto[] Questions,
    SearchHitDto[] Email,
    string[] Skipped,
    string[] Unavailable
);
