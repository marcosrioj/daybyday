using System.Diagnostics.CodeAnalysis;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Security.Common.Persistence.Activity;

// How the text of an activity entry is stored. An assistant writes the detail in its own words and can quote an answer,
// and the changes hold the old and the new text, so both are encrypted in every entry. The key is null for a user who has
// none yet, whose text is plain. Every read and write of these two columns goes through here.
public static class ActivityCipher
{
    private const string Detail = "activity.detail";
    private const string Changes = "activity.changes";

    public static string SealDetail(this UserKey? key, Guid entry, string detail) =>
        key == null ? detail : key.Seal(detail, entry, Detail);

    public static string OpenDetail(this UserKey? key, Guid entry, string detail) =>
        key == null ? detail : key.Open(detail, entry, Detail);

    [return: NotNullIfNotNull(nameof(json))]
    public static string? SealChanges(this UserKey? key, Guid entry, string? json) =>
        key == null ? json : key.Seal(json, entry, Changes);

    [return: NotNullIfNotNull(nameof(json))]
    public static string? OpenChanges(this UserKey? key, Guid entry, string? json) =>
        key == null ? json : key.Open(json, entry, Changes);

    // A whole row at once, for the work that moves rows: a backup, a restore and a new key.
    public static void Seal(this UserKey? key, ActivityEntry row)
    {
        row.Detail = key.SealDetail(row.Id, row.Detail);
        row.ChangesJson = key.SealChanges(row.Id, row.ChangesJson);
    }

    public static void Open(this UserKey? key, ActivityEntry row)
    {
        row.Detail = key.OpenDetail(row.Id, row.Detail);
        row.ChangesJson = key.OpenChanges(row.Id, row.ChangesJson);
    }
}
