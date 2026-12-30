using System.Text;
using System.Text.RegularExpressions;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// Reads the bytes of a message as a mail service does: it unfolds the headers, decodes their words and takes the files out.
// It knows only what DayByDay writes, and fails on anything else.
internal static partial class FakeMime
{
    internal sealed record Part((string Name, string Value)[] Headers, string Body)
    {
        public string? Header(string name) =>
            Headers
                .Where(header => header.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                .Select(header => header.Value)
                .FirstOrDefault();
    }

    [GeneratedRegex(@"\r\n[ \t]+")]
    private static partial Regex Folds();

    [GeneratedRegex(@"=\?UTF-8\?B\?(?<text>[^?]*)\?=(\s+(?==\?))?")]
    private static partial Regex Words();

    [GeneratedRegex(@"boundary=""?(?<name>[^"";]+)""?")]
    private static partial Regex Boundary();

    [GeneratedRegex(@"filename=""(?<name>[^""]*)""")]
    private static partial Regex PlainName();

    [GeneratedRegex(@"filename\*(?<index>\d+\*)?=(UTF-8'')?(?<name>[^;]*)")]
    private static partial Regex EncodedName();

    public static FakeMail Read(byte[] bytes)
    {
        var message = Split(Encoding.UTF8.GetString(bytes));
        // How it is packed is nothing that a reader sees among the headers.
        var headers = message
            .Headers.Where(header =>
                !header.Name.StartsWith("Content-", StringComparison.Ordinal) && header.Name != "MIME-Version"
            )
            .ToList();
        var type = message.Header("Content-Type")!;
        if (type.StartsWith("text/plain", StringComparison.Ordinal))
        {
            return new() { Headers = headers, Text = Text(message) };
        }
        var parts = Parts(message.Body, type);
        return new()
        {
            Headers = headers,
            Text = Text(parts[0]),
            Files =
            [
                .. parts[1..]
                    .Select(part => new FakeFile(
                        Name(part.Header("Content-Disposition")!),
                        part.Header("Content-Type")!.Split(';')[0],
                        Decoded(part)
                    )),
            ],
        };
    }

    public static Part[] Parts(string body, string type)
    {
        var line = "--" + Boundary().Match(type).Groups["name"].Value;
        return [.. body.Split(line)[1..^1].Select(part => Split(part["\r\n".Length..^"\r\n".Length]))];
    }

    private static Part Split(string message)
    {
        var end = message.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        var headers = Folds()
            .Replace(message[..end], " ")
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(':', 2))
            .Select(pair =>
                (
                    pair[0],
                    Words()
                        .Replace(pair[1].Trim(), word =>
                            Encoding.UTF8.GetString(Convert.FromBase64String(word.Groups["text"].Value))
                        )
                )
            )
            .ToArray();
        return new(headers, message[(end + "\r\n\r\n".Length)..]);
    }

    private static byte[] Decoded(Part part)
    {
        if (part.Header("Content-Transfer-Encoding") != "base64")
        {
            throw new NotSupportedException("The fake mailbox reads only base64.");
        }
        return Convert.FromBase64String(part.Body);
    }

    private static string Text(Part part) => Encoding.UTF8.GetString(Decoded(part)).ReplaceLineEndings("\n");

    private static string Name(string disposition) =>
        PlainName().Match(disposition) is { Success: true } plain
            ? plain.Groups["name"].Value
            : Uri.UnescapeDataString(
                string.Concat(
                    EncodedName().Matches(disposition).Select(match => match.Groups["name"].Value.Trim())
                )
            );
}
