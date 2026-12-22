using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Common.Infrastructure.Storage;

// Keys are lower-level than file names, so they follow one rule everywhere: relative, slash separated, no dot segments and
// only characters that every provider accepts. A caller never builds a key from text a person typed.
public static class ObjectKeys
{
    public const int MaxLength = 512;

    // The top-level areas of the installation's bucket. An export or a migration to another provider copies exactly these.
    public static readonly string[] Roots = ["attachments/", "backups/", "private/"];

    public static bool Valid(string? key) =>
        key is { Length: > 0 and <= MaxLength }
        && key[0] != '/'
        && key[^1] != '/'
        && key.Split('/').All(Segment);

    public static bool ValidPrefix(string? prefix) =>
        prefix is { Length: > 1 and <= MaxLength } && prefix[^1] == '/' && Valid(prefix[..^1]);

    public static string Checked(string? key) =>
        Valid(key) ? key! : throw new ApiErrorException("storage_key_invalid", 500);

    public static string CheckedPrefix(string? prefix) =>
        ValidPrefix(prefix) ? prefix! : throw new ApiErrorException("storage_key_invalid", 500);

    private static bool Segment(string part) =>
        part.Length is > 0 and <= 255
        && part is not ("." or "..")
        && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}
