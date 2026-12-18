using System.Text.Json;
using System.Text.Json.Serialization;

namespace DayByDay.Security.Common.Persistence.Activity;

public static class ActivityChanges
{
    private const int MaxLength = 1_000_000;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 3,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static string Encode(ActivityField[] fields)
    {
        Validate(fields);
        var json = JsonSerializer.Serialize(fields, Options);
        return json.Length <= MaxLength ? json : throw new JsonException();
    }

    public static ActivityField[] Decode(string json)
    {
        if (json is not { Length: > 0 and <= MaxLength })
        {
            throw new JsonException();
        }
        var fields = JsonSerializer.Deserialize<ActivityField[]>(json, Options) ?? throw new JsonException();
        Validate(fields);
        return fields;
    }

    private static void Validate(ActivityField[] fields)
    {
        if (fields is not { Length: > 0 and <= 32 })
        {
            throw new JsonException();
        }
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var change in fields)
        {
            if (
                change == null
                || string.IsNullOrWhiteSpace(change.Field)
                || change.Field.Length > 64
                || change.Field.Any(char.IsControl)
                || !names.Add(change.Field)
                || !ValidValue(change.Before)
                || !ValidValue(change.After)
                || (
                    change.Before == change.After && change.Before is not ("[redacted]" or "[value too long]")
                )
            )
            {
                throw new JsonException();
            }
        }
    }

    private static bool ValidValue(string? value) =>
        value == null || (value.Length <= 16_384 && !value.Contains('\0'));
}
