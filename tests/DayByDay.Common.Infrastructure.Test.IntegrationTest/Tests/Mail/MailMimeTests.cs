using System.Text;
using DayByDay.Mail.Business.Message.Google;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

public sealed class MailMimeTests
{
    private static string Encode(string text) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void BuildsAPlainTextMessageWithEncodedHeadersAndBody()
    {
        var raw = MailMime.Build(
            "owner@example.test",
            ["first@example.test"],
            ["second@example.test"],
            [],
            "Réunion confirmée — très longue ligne de sujet pour vérifier le pliage",
            "Line one\nLigne deux é"
        );
        var text = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(raw));
        var parts = text.Split("\r\n\r\n", 2);
        var head = parts[0];
        Assert.Contains("From: owner@example.test\r\n", head);
        Assert.Contains("To: first@example.test\r\n", head);
        Assert.Contains("Cc: second@example.test\r\n", head);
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
    public void ReadsInlinePlainTextBeforeHtmlAndIgnoresAttachments()
    {
        var payload = new GoogleMail.Part(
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
        Assert.Equal("Sender <sender@example.test>", MailMime.Find(payload, "from"));
        Assert.Equal("Plain body\n\nnext", MailMime.Text(payload, 100));
    }

    [Fact]
    public void HtmlFallbackKeepsVisibleTextAndBoundsTheResult()
    {
        var html =
            "<html><head><title>x</title></head><style>p{}</style><body><p>Dinner &amp; drinks</p>"
            + "<script>alert(1)</script><div>Friday 7 pm</div></body></html>";
        var payload = new GoogleMail.Part("text/html", null, null, new(Encode(html)), null);
        Assert.Equal("Dinner & drinks\nFriday 7 pm", MailMime.Text(payload, 100));
        Assert.Equal("Dinner\n[truncated]", MailMime.Text(payload, 6));
        Assert.Equal("", MailMime.Text(null, 100));
    }
}
