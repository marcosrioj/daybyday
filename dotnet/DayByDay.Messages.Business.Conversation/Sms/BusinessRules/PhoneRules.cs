using System.Collections.Frozen;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Messages.Constants;

namespace DayByDay.Messages.Business.Conversation.Sms.BusinessRules;

// Phone numbers as E.164. The countries that share +1 are told apart by the area code.
internal static class PhoneRules
{
    public const string Canada = "CA";

    // The geographic area codes in service in Canada, checked with the Canadian Numbering Administrator (cnac.ca) on
    // 2026-12-28. Codes that the regulator approved for later count from the day they come into service.
    private static readonly FrozenSet<string> Canadian = new[]
    {
        // Alberta
        "368",
        "403",
        "587",
        "780",
        "825",
        // British Columbia
        "236",
        "250",
        "257",
        "604",
        "672",
        "778",
        // Manitoba
        "204",
        "431",
        "584",
        // New Brunswick
        "428",
        "506",
        // Newfoundland and Labrador
        "709",
        "879",
        // Nova Scotia and Prince Edward Island
        "782",
        "902",
        // Ontario
        "226",
        "249",
        "289",
        "343",
        "365",
        "382",
        "416",
        "437",
        "519",
        "548",
        "613",
        "647",
        "683",
        "705",
        "742",
        "753",
        "807",
        "905",
        "942",
        // Quebec
        "263",
        "354",
        "367",
        "418",
        "438",
        "450",
        "468",
        "514",
        "579",
        "581",
        "819",
        "873",
        // Saskatchewan
        "306",
        "474",
        "639",
        // Northwest Territories, Nunavut and Yukon
        "867",
    }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, DateOnly> Planned = new Dictionary<string, DateOnly>
    {
        ["273"] = new(2027, 2, 27),
        ["851"] = new(2028, 5, 27),
        ["568"] = new(2028, 6, 10),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    // The number as E.164, or null. Spaces, hyphens, dots and brackets are accepted, and so are ten digits without a
    // country code, which are read as +1. Letters and extensions are not.
    public static string? Normalize(string? raw)
    {
        var text = raw?.Trim() ?? "";
        if (text.Length is 0 or > SmsLimits.MaxNumber)
        {
            return null;
        }
        var plus = text[0] == '+';
        var digits = new List<char>(15);
        foreach (var c in plus ? text[1..] : text)
        {
            if (char.IsAsciiDigit(c))
            {
                digits.Add(c);
            }
            else if (c is not (' ' or '-' or '.' or '(' or ')'))
            {
                return null;
            }
        }
        var number = new string([.. digits]);
        return number.Length switch
        {
            10 when !plus => "+1" + number,
            11 when number[0] == '1' => "+" + number,
            >= 8 and <= 15 when plus => "+" + number,
            _ => null,
        };
    }

    // CA for a valid Canadian number that is in service on this day, else null.
    public static string? Country(string? number, DateOnly today) =>
        number is { Length: 12 }
        && number.StartsWith("+1", StringComparison.Ordinal)
        && number.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0
        // The three digits after the area code start with 2 to 9.
        && number[5] is >= '2' and <= '9'
        && InService(number.Substring(2, 3), today)
            ? Canada
            : null;

    // Numbers from 555-0100 to 555-0199 are kept for fiction in every area code. Simulation accepts no other, so that no
    // real phone is typed into it.
    public static bool IsFictional(string number) =>
        number.Length == 12 && number.AsSpan(5, 5).SequenceEqual("55501");

    // A sender that somebody types into simulation: a fictional number, or a short code or a name such as a company uses.
    public static string Simulated(string raw)
    {
        var text = raw.Trim();
        return Normalize(text) is { } number && IsFictional(number) ? number
            : text.Length is >= 3 and <= 11
            && (text.All(char.IsAsciiDigit) ? text.Length <= 6 : text.Any(char.IsAsciiLetter))
            && text.All(c => char.IsAsciiLetterOrDigit(c) || c == ' ')
                ? text
            : throw ApiErrorException.Rejected(
                "invalid_message",
                "number",
                "Use a number from 555-0100 to 555-0199 with an area code, or a name of 3 to 11 letters."
            );
    }

    // Whether a text can go to it. A short code, and a name in the place of a number, belong to a company and only send.
    public static bool IsPhone(string number) => number.StartsWith('+');

    // The number with only its last four digits, for every place that does not send to it. What a company sends from says
    // nothing about a person and stays as it is.
    public static string Mask(string number) =>
        !IsPhone(number)
            ? number.Length > 0
                ? number
                : "\u2022\u2022\u2022\u2022"
            : IsNorthAmerican(number)
                ? $"+1 \u2022\u2022\u2022 \u2022\u2022\u2022 {number[^4..]}"
                : $"\u2022\u2022\u2022 \u2022\u2022\u2022 {number[^4..]}";

    // The whole number as people here write it, for the user who has to know who wrote to them.
    public static string Show(string number) =>
        IsNorthAmerican(number) ? $"+1 {number[2..5]}-{number[5..8]}-{number[8..]}" : number;

    private static bool IsNorthAmerican(string number) =>
        number.Length == 12 && number.StartsWith("+1", StringComparison.Ordinal);

    private static bool InService(string area, DateOnly today) =>
        Canadian.Contains(area) || (Planned.TryGetValue(area, out var from) && today >= from);
}
