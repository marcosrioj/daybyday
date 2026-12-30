using System.Collections.Frozen;

namespace DayByDay.Messages.Business.Conversation.Sms.BusinessRules;

// How many segments a final text needs. A message with only characters of the GSM alphabet holds 160 of them, or 153 in
// each part of a longer one. Any other character makes the whole message Unicode, with 70 and 67.
internal static class SegmentRules
{
    public const string Gsm = "GSM-7";
    public const string Unicode = "UCS-2";

    private const string Basic =
        "@\u00a3$\u00a5\u00e8\u00e9\u00f9\u00ec\u00f2\u00c7\n\u00d8\u00f8\r\u00c5\u00e5\u0394_\u03a6\u0393\u039b\u03a9\u03a0\u03a8\u03a3\u0398\u039e\u00c6\u00e6\u00df\u00c9 !\"#\u00a4%&'()*+,-./0123456789:;<=>?"
        + "\u00a1ABCDEFGHIJKLMNOPQRSTUVWXYZ\u00c4\u00d6\u00d1\u00dc\u00a7\u00bfabcdefghijklmnopqrstuvwxyz\u00e4\u00f6\u00f1\u00fc\u00e0";

    // Each of these takes the place of two characters.
    private const string Extended = "\f^{}\\[~]|\u20ac";

    private static readonly FrozenDictionary<char, int> Sizes = Basic
        .Select(c => (c, 1))
        .Concat(Extended.Select(c => (c, 2)))
        .ToFrozenDictionary(pair => pair.c, pair => pair.Item2);

    public sealed record Size(string Encoding, int Units, int Segments);

    public static Size Measure(string text)
    {
        var units = 0;
        foreach (var c in text)
        {
            if (!Sizes.TryGetValue(c, out var size))
            {
                return new(Unicode, text.Length, Parts(text, 70, 67, static _ => 1));
            }
            units += size;
        }
        return new(Gsm, units, Parts(text, 160, 153, static c => Sizes[c]));
    }

    // A character that takes two places, and a pair of halves of one Unicode character, never crosses two segments.
    private static int Parts(string text, int single, int part, Func<char, int> size)
    {
        var total = 0;
        foreach (var c in text)
        {
            total += size(c);
        }
        if (total <= single)
        {
            return 1;
        }
        var parts = 1;
        var used = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var need = size(text[index]);
            if (char.IsHighSurrogate(text[index]) && index + 1 < text.Length)
            {
                need += size(text[++index]);
            }
            if (used + need > part)
            {
                parts++;
                used = 0;
            }
            used += need;
        }
        return parts;
    }
}
