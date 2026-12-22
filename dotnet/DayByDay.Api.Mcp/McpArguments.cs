using System.Globalization;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Api.Mcp;

// Compares the arguments of a call with the schema that its tool publishes, so a malformed one answers with its field and
// its rule. The SDK refuses the same arguments without saying which. Limits belong to the services, which name them too.
internal static class McpArguments
{
    // A name can be one the caller made up, so only this much of it goes back.
    private const int MaxName = 64;

    // The first value that does not fit, or null when every one does. A schema in a form that this class does not read,
    // such as a map, is left to the SDK.
    public static ApiErrorException? Check(JsonElement schema, JsonElement value, string path = "arguments")
    {
        if (!schema.TryGetProperty("type", out _))
        {
            return null;
        }
        if (value.ValueKind == JsonValueKind.Null)
        {
            return Allows(schema, "null") ? null : Invalid(path, "Send a value. Null is not accepted here.");
        }
        if (Allows(schema, "object"))
        {
            return value.ValueKind != JsonValueKind.Object ? Invalid(path, "Send an object.")
                : schema.TryGetProperty("properties", out var known) ? Fields(schema, known, value, path)
                : null;
        }
        if (Allows(schema, "array"))
        {
            return value.ValueKind != JsonValueKind.Array ? Invalid(path, "Send a list.")
                : schema.TryGetProperty("items", out var rule)
                    ? value
                        .EnumerateArray()
                        .Select((item, index) => Check(rule, item, $"{path}[{index}]"))
                        .FirstOrDefault(error => error != null)
                : null;
        }
        if (Allows(schema, "integer"))
        {
            return Whole(value) ? null : Invalid(path, "Send a whole number.");
        }
        if (Allows(schema, "boolean"))
        {
            return value.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? null
                : Invalid(path, "Send true or false.");
        }
        return value.ValueKind != JsonValueKind.String
            ? Invalid(path, "Send text.")
            : McpAccess.Text(schema, "format") switch
            {
                "date" when !Date(value) => Invalid(path, "Use a date as YYYY-MM-DD."),
                "date-time" when !value.TryGetDateTimeOffset(out _) => Invalid(
                    path,
                    "Use an instant as YYYY-MM-DDTHH:MM:SSZ."
                ),
                "uuid" when !value.TryGetGuid(out _) => Invalid(path, "Use a UUID with dashes."),
                _ => null,
            };
    }

    private static ApiErrorException? Fields(
        JsonElement schema,
        JsonElement known,
        JsonElement value,
        string path
    )
    {
        string At(string name) => path == "arguments" ? name : $"{path}.{name}";

        foreach (var field in value.EnumerateObject())
        {
            var error = known.TryGetProperty(field.Name, out var rule)
                ? Check(rule, field.Value, At(field.Name))
                : Invalid(
                    At(field.Name.Length > MaxName ? field.Name[..MaxName] : field.Name),
                    "The tool has no such field."
                );
            if (error != null)
            {
                return error;
            }
        }
        return
            schema.TryGetProperty("required", out var required)
            && required
                .EnumerateArray()
                .Select(item => item.GetString()!)
                .FirstOrDefault(name => !value.TryGetProperty(name, out _))
                is { } missing
            ? Invalid(At(missing), "This field is required.")
            : null;
    }

    private static bool Allows(JsonElement schema, string type)
    {
        var types = schema.GetProperty("type");
        return types.ValueKind == JsonValueKind.Array
            ? types.EnumerateArray().Any(item => item.ValueEquals(type))
            : types.ValueEquals(type);
    }

    // The SDK reads a number from text as well.
    private static bool Whole(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number
            ? value.TryGetInt32(out _)
            : value.ValueKind == JsonValueKind.String
                && int.TryParse(
                    value.GetString(),
                    NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture,
                    out _
                );

    private static bool Date(JsonElement value) =>
        DateOnly.TryParseExact(
            value.GetString(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out _
        );

    private static ApiErrorException Invalid(string field, string reason) =>
        ApiErrorException.Rejected("invalid_arguments", field, reason);
}
