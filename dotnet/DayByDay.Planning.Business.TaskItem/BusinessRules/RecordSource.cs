using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Where a task or an event came from, saved in its Provider and ExternalId. An email, an event of another calendar and a
// typed request keep the same source in every attempt and in every language, so a repeated create is recognized by it
// and never by the wording.
internal readonly record struct RecordSource(string Provider, string ExternalId)
{
    // What the two columns hold.
    public const int MaxProvider = 16;
    public const int MaxExternalId = 256;

    // Names the requests that nothing outside this app identifies. A caller cannot use it.
    private const string App = "daybyday";

    // How often one source can make a record again after the earlier one was deleted, and still be recognized.
    private const int Lives = 4;

    // The source that a caller names, or null when it names none.
    public static RecordSource? Named(
        string? provider,
        string? externalId,
        Func<string, string, ApiErrorException> invalid
    )
    {
        if (provider == null && externalId == null)
        {
            return null;
        }
        var name = provider?.Trim().ToLowerInvariant() ?? "";
        if (
            name.Length is 0 or > MaxProvider
            || name == App
            || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')
        )
        {
            throw invalid(
                "provider",
                $"Name the source in 1 to {MaxProvider} letters, digits or dashes, such as gmail or outlook-calendar, and send it with externalId."
            );
        }
        var id = externalId?.Trim() ?? "";
        // An email client shows a Message-ID with or without its angle brackets.
        if (id.StartsWith('<') && id.EndsWith('>'))
        {
            id = id[1..^1].Trim();
        }
        return id.Length is 0 or > MaxExternalId || id.Any(char.IsControl)
            ? throw invalid(
                "externalId",
                $"Send the ID that the source has at its provider, in 1 to {MaxExternalId} characters, with provider."
            )
            : new RecordSource(name, id);
    }

    // The source of a typed request: its title, its date and the place that tells two requests with one title apart.
    public static RecordSource Typed(string title, params ReadOnlySpan<object?> parts)
    {
        var text = new StringBuilder(Name(title));
        foreach (var part in parts)
        {
            text.Append('\n')
                .Append(
                    part switch
                    {
                        DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        DateTimeOffset instant => instant.UtcDateTime.ToString(
                            "s",
                            CultureInfo.InvariantCulture
                        ),
                        _ => part?.ToString(),
                    }
                );
        }
        return new(App, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))));
    }

    // A title without case, accents or repeated spaces.
    public static string Name(string title) =>
        string.Join(
            ' ',
            PlanningText.Fold(title).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        );

    // The IDs that the records of a named source take, one after the other. The copy at a provider takes the place of the
    // source in the row, and the record is still found by its ID. A deleted record keeps its own ID, so the next record
    // takes the one after it.
    public Guid[] Ids(Guid userId, string kind)
    {
        var text = $"{userId:N}\n{kind}\n{Provider}\n{ExternalId}\n";
        return
        [
            .. Enumerable
                .Range(0, Lives)
                .Select(life => new Guid(
                    SHA256
                        .HashData(Encoding.UTF8.GetBytes(text + life.ToString(CultureInfo.InvariantCulture)))
                        .AsSpan(0, 16)
                )),
        ];
    }
}
