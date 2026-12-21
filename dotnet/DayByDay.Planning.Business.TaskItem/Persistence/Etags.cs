using System.Globalization;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// A record's etag is its version. A write succeeds only for the version the caller last read.
internal static class Etags
{
    public static string Of(int version) => "v" + version.ToString(CultureInfo.InvariantCulture);

    public static bool Matches(string? etag, int version) =>
        etag != null
        && etag.Length > 1
        && etag[0] == 'v'
        && int.TryParse(etag.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
        && parsed == version;
}
