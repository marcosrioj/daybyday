using System.Text;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Common.Persistence.Encryption;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Email;

public sealed class EmailMimeTests
{
    private static EmailHeaders Headers(string subject) =>
        new("", "", subject, "user@example.test", [], ["first@example.test"], [], []);

    private static string Encode(string text) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void BuildsAPlainTextMessageWithEncodedHeadersAndBody()
    {
        var id = Guid.NewGuid();
        var headers = Headers("Réunion confirmée — très longue ligne de sujet pour vérifier le pliage") with
        {
            Cc = ["second@example.test"],
        };
        var raw = EmailMime.Build(id, headers, "Line one\nLigne deux é", []);
        // The same email gives the same bytes, so what is sent can be compared with what was approved.
        Assert.Equal(raw, EmailMime.Build(id, headers, "Line one\nLigne deux é", []));
        var text = Encoding.UTF8.GetString(raw);
        var parts = text.Split("\r\n\r\n", 2);
        var head = parts[0];
        Assert.Contains("From: user@example.test\r\n", head);
        Assert.Contains("To: first@example.test\r\n", head);
        Assert.Contains("Cc: second@example.test\r\n", head);
        Assert.Contains($"X-Entity-Ref-ID: {id:N}\r\n", head);
        Assert.DoesNotContain("Bcc:", head);
        Assert.Contains("Content-Type: text/plain; charset=\"UTF-8\"", head);
        Assert.All(head.Split("\r\n"), line => Assert.True(line.Length <= 78, line));
        Assert.All(head, c => Assert.True(c < 128));
        var subject = string.Concat(
            head.Split("\r\n")
                .SkipWhile(line => !line.StartsWith("Subject:", StringComparison.Ordinal))
                .TakeWhile(line =>
                    line.StartsWith("Subject:", StringComparison.Ordinal) || line.StartsWith(' ')
                )
                .Select(line => line.Replace("Subject: ", "", StringComparison.Ordinal).Trim())
                .Select(word => Encoding.UTF8.GetString(Convert.FromBase64String(word[10..^2])))
        );
        Assert.Equal("Réunion confirmée — très longue ligne de sujet pour vérifier le pliage", subject);
        Assert.Equal(
            "Line one\r\nLigne deux é",
            Encoding.UTF8.GetString(
                Convert.FromBase64String(parts[1].Replace("\r\n", "", StringComparison.Ordinal))
            )
        );
    }

    [Fact]
    public void AttachmentsMakeAMixedMessageWithEncodedNames()
    {
        var pdf = new byte[200];
        Random.Shared.NextBytes(pdf);
        var id = Guid.NewGuid();
        var raw = Encoding.ASCII.GetString(
            EmailMime.Build(
                id,
                Headers("Sample report"),
                "See the files.",
                [
                    new("report.csv", "text/csv", "a,b\n1,2\n"u8.ToArray(), true),
                    new("Résumé du mois.pdf", "application/pdf", pdf, false),
                ]
            )
        );
        Assert.All(raw, c => Assert.True(c < 128));
        Assert.All(raw.Split("\r\n"), line => Assert.True(line.Length <= 78, line));
        var head = raw.Split("\r\n\r\n", 2)[0];
        var boundary = head.Split("boundary=\"")[1].Split('"')[0];
        Assert.Equal($"part-{id:N}", boundary);
        Assert.EndsWith("--" + boundary + "--\r\n", raw, StringComparison.Ordinal);
        var parts = raw.Split("--" + boundary)[1..^1]
            .Select(part => part.Trim('\r', '\n').Split("\r\n\r\n", 2))
            .Select(part => (Head: part[0].Replace("\r\n ", " ", StringComparison.Ordinal), Body: part[1]))
            .ToArray();
        Assert.Equal(3, parts.Length);
        Assert.Contains("Content-Type: text/plain; charset=\"UTF-8\"", parts[0].Head);
        Assert.Equal("See the files.", Decode(parts[0].Body));
        Assert.Contains("Content-Type: text/csv; charset=\"UTF-8\"; name=\"report.csv\"", parts[1].Head);
        Assert.Contains("Content-Disposition: attachment; filename=\"report.csv\"", parts[1].Head);
        Assert.Equal("a,b\n1,2\n", Decode(parts[1].Body));
        Assert.Contains(
            "Content-Type: application/pdf; name*=UTF-8''R%C3%A9sum%C3%A9%20du%20mois.pdf",
            parts[2].Head
        );
        Assert.Contains("filename*=UTF-8''R%C3%A9sum%C3%A9%20du%20mois.pdf", parts[2].Head);
        Assert.Equal(
            pdf,
            Convert.FromBase64String(parts[2].Body.Replace("\r\n", "", StringComparison.Ordinal))
        );
    }

    [Fact]
    public void LongNamesUseContinuationsThatNeverSplitAByte()
    {
        var name = string.Concat(Enumerable.Repeat("é日", 40)) + ".txt";
        var lines = EmailMime
            .Parameter("filename", name)
            .Split("\r\n ", StringSplitOptions.RemoveEmptyEntries);
        Assert.True(lines.Length > 1);
        Assert.All(lines, line => Assert.True(line.Length <= 78, line));
        Assert.StartsWith("filename*0*=UTF-8''", lines[0], StringComparison.Ordinal);
        var encoded = string.Concat(
            lines.Select(
                (line, index) =>
                    line.TrimEnd(';')[($"filename*{index}*=" + (index == 0 ? "UTF-8''" : "")).Length..]
            )
        );
        Assert.Equal(name, Uri.UnescapeDataString(encoded));
        Assert.Equal("\r\n filename=\"plain name.txt\"", EmailMime.Parameter("filename", "plain name.txt"));
    }

    private static string Decode(string body) =>
        Encoding.UTF8.GetString(Convert.FromBase64String(body.Replace("\r\n", "", StringComparison.Ordinal)));

    [Fact]
    public void ReadsInlinePlainTextBeforeHtmlAndIgnoresAttachments()
    {
        var payload = new EmailPart(
            "multipart/mixed",
            null,
            [new("Subject", "Sample"), new("From", "Sender <sender@example.test>")],
            null,
            [
                new("text/plain", "notes.txt", null, new(Encode("attachment text")), null),
                new(
                    "multipart/alternative",
                    null,
                    null,
                    null,
                    [
                        new("text/html", null, null, new(Encode("<p>Html</p>")), null),
                        new("text/plain", null, null, new(Encode("Plain   body\r\n\r\n\r\n\r\nnext")), null),
                    ]
                ),
            ]
        );
        Assert.Equal("Sender <sender@example.test>", EmailMime.Find(payload, "from"));
        Assert.Equal("Plain body\n\nnext", EmailMime.Text(payload, 100));
    }

    [Fact]
    public void HtmlFallbackKeepsVisibleTextAndBoundsTheResult()
    {
        var html =
            "<html><head><title>x</title></head><style>p{}</style><body><p>Dinner &amp; drinks</p>"
            + "<script>alert(1)</script><div>Friday 7 pm</div></body></html>";
        var payload = new EmailPart("text/html", null, null, new(Encode(html)), null);
        Assert.Equal("Dinner & drinks\nFriday 7 pm", EmailMime.Text(payload, 100));
        Assert.Equal("Dinner\n[truncated]", EmailMime.Text(payload, 6));
        Assert.Equal("", EmailMime.Text(null, 100));
    }
}
