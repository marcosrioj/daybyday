namespace DayByDay.Common.Infrastructure.Storage.S3;

// Where the files live. The values come from the installation, never from the owner's browser: the endpoint and the
// keys decide who can read every attachment and backup. A key can be given as a value or as the path of a file that
// holds it (DAY_STORAGE_ACCESS_KEY_FILE), so a container can read it from a mounted secret.
public sealed record StorageOptions(
    string? Endpoint,
    string Bucket,
    string Region,
    string? AccessKey,
    string? SecretKey,
    bool PathStyle
)
{
    public const string DefaultBucket = "daybyday";
    public const string DefaultRegion = "us-east-1";

    public bool Configured => !string.IsNullOrEmpty(AccessKey) && !string.IsNullOrEmpty(SecretKey);

    public static StorageOptions FromEnvironment() => From(Environment.GetEnvironmentVariable);

    public static StorageOptions From(Func<string, string?> read)
    {
        var endpoint = read("DAY_STORAGE_ENDPOINT");
        var bucket = read("DAY_STORAGE_BUCKET") is { Length: > 0 } named ? named : DefaultBucket;
        var region = read("DAY_STORAGE_REGION") is { Length: > 0 } where ? where : DefaultRegion;
        return new StorageOptions(
            Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
                ? uri.GetLeftPart(UriPartial.Authority)
                : null,
            ValidBucket(bucket) ? bucket : DefaultBucket,
            region,
            Secret(read, "DAY_STORAGE_ACCESS_KEY"),
            Secret(read, "DAY_STORAGE_SECRET_KEY"),
            read("DAY_STORAGE_PATH_STYLE") is not ("0" or "false" or "False")
        );
    }

    // The S3 naming rules that every provider accepts.
    public static bool ValidBucket(string name) =>
        name.Length is >= 3 and <= 63
        && name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '.')
        && char.IsAsciiLetterOrDigit(name[0])
        && char.IsAsciiLetterOrDigit(name[^1]);

    private static string? Secret(Func<string, string?> read, string name)
    {
        if (read(name) is { Length: > 0 } direct)
        {
            return direct.Trim();
        }
        try
        {
            return read(name + "_FILE") is { Length: > 0 } path && File.Exists(path)
                ? File.ReadAllText(path).Trim()
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
