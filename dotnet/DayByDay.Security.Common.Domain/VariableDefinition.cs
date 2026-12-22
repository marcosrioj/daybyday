namespace DayByDay.Security.Common.Domain;

// One setting an admin can change without touching the host. Name is also the name of the environment variable that
// supplies the value until one is saved.
public sealed record VariableDefinition(
    string Name,
    string Group,
    VariableKind Kind,
    string Default,
    string Summary,
    int Min = 0,
    int Max = 0,
    string? RequiredPath = null,
    bool Clamp = false,
    string? Pattern = null,
    IReadOnlyList<string>? Choices = null,
    bool Required = false
)
{
    // The value an environment variable supplies. It is as strict as Normalize, except that a count marked
    // Clamp is pulled into its range. Anything else that is not
    // valid is ignored, so a typo never removes a limit.
    public string? Seed(string? raw) =>
        Clamp && Kind == VariableKind.Count && int.TryParse(raw?.Trim(), out var number)
            ? Math.Clamp(number, Min, Max).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : Normalize(raw);

    // The stored form of a value, or null when it is not valid for this variable. A flag is stored as 1 or 0.
    public string? Normalize(string? raw)
    {
        var text = raw?.Trim() ?? "";
        switch (Kind)
        {
            case VariableKind.Flag:
                return text.ToLowerInvariant() switch
                {
                    "1" or "true" => "1",
                    "0" or "false" => "0",
                    _ => null,
                };
            case VariableKind.Count:
                return
                    int.TryParse(text, System.Globalization.NumberStyles.None, null, out var number)
                    && number >= Min
                    && number <= Max
                    ? number.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : null;
            case VariableKind.Choice:
                return Choices?.FirstOrDefault(choice =>
                    string.Equals(choice, text, StringComparison.OrdinalIgnoreCase)
                );
            case VariableKind.Name:
                return
                    text.Length == 0 && !Required
                    || text.Length > 0
                        && text.Length <= 320
                        && System.Text.RegularExpressions.Regex.IsMatch(
                            text,
                            $@"\A(?:{Pattern})\z",
                            System.Text.RegularExpressions.RegexOptions.CultureInvariant
                        )
                    ? text
                    : null;
            default:
                if (text.Length == 0)
                {
                    return "";
                }
                return
                    text.Length <= 300
                    && Uri.TryCreate(text, UriKind.Absolute, out var address)
                    && address.Scheme == Uri.UriSchemeHttps
                    && string.IsNullOrEmpty(address.UserInfo)
                    && address.Query == ""
                    && address.Fragment == ""
                    && (RequiredPath == null || address.AbsolutePath == RequiredPath)
                    ? address.AbsoluteUri
                    : null;
        }
    }
}
