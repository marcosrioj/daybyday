using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Models.Mail.Dtos.Mail;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

// Replies and forwards take addresses and threading from untrusted email headers.
public sealed class MailComposeTests
{
    private const string Owner = "owner@example.test";

    private static GoogleMail.Message Original(params (string Name, string Value)[] headers) =>
        new(
            "m1",
            "t1",
            ["INBOX"],
            "",
            "1797613200000",
            new GoogleMail.Part(
                "text/plain",
                "",
                headers.Select(header => new GoogleMail.Header(header.Name, header.Value)).ToArray(),
                new GoogleMail.Body(null),
                null
            )
        );

    [Fact]
    public void RepliesGoToReplyToAndNeverToTheOwner()
    {
        var original = Original(
            ("From", "Sender <sender@example.test>"),
            ("Reply-To", "team@example.test"),
            ("To", "Owner <OWNER@example.test>, colleague@example.test"),
            ("Cc", "cc@example.test, owner@example.test"),
            ("Subject", "RE: Plan")
        );
        var reply = MailCompose.ForReply(original, Owner, all: false);
        Assert.Equal(["team@example.test"], reply.To);
        Assert.Empty(reply.Cc);
        Assert.Equal("RE: Plan", reply.Subject);

        var all = MailCompose.ForReply(original, Owner, all: true);
        Assert.Equal(["team@example.test", "colleague@example.test"], all.To);
        Assert.Equal(["cc@example.test"], all.Cc);
    }

    [Fact]
    public void AReplyToTheOwnersOwnMessageGoesToItsRecipients()
    {
        var original = Original(
            ("From", Owner),
            ("To", "first@example.test"),
            ("Cc", "second@example.test"),
            ("Subject", "Plan")
        );
        var reply = MailCompose.ForReply(original, Owner, all: false);
        Assert.Equal(["first@example.test"], reply.To);
        Assert.Equal(["second@example.test"], reply.Cc);
        Assert.Equal("Re: Plan", reply.Subject);
    }

    [Fact]
    public void HeaderTextFromGmailCannotAddHeadersOrRecipients()
    {
        var original = Original(
            ("From", "Sender <sender@example.test>\r\nBcc: hidden@example.test"),
            ("Subject", "Plan\r\nBcc: hidden@example.test"),
            ("Message-ID", "<id-1@example.test>\r\nBcc: hidden@example.test"),
            (
                "References",
                string.Join(' ', Enumerable.Range(0, 30).Select(i => $"<ref-{i}@example.test>"))
                    + " <bad id@x>"
            )
        );
        var reply = MailCompose.ForReply(original, Owner, all: true);
        // The sender chooses where replies go, as Reply-To allows. They cannot add a header or a Bcc.
        Assert.All(reply.To.Concat(reply.Cc), address => Assert.True(MailRules.IsAddress(address)));
        var raw = Encoding.UTF8.GetString(
            MailMime.Build(Owner, reply.To, reply.Cc, [], reply.Subject, "Text.", [], reply.Headers)
        );
        Assert.DoesNotContain("\r\nBcc:", raw);
        Assert.Equal(2, raw.Split("\r\nSubject:").Length);
        Assert.DoesNotContain(reply.Subject, char.IsControl);
        var headers = reply.Headers.ToDictionary(header => header.Key, header => header.Value);
        Assert.Equal("<id-1@example.test>", headers["In-Reply-To"]);
        var references = headers["References"].Split(' ');
        Assert.Equal(20, references.Length);
        Assert.Equal("<id-1@example.test>", references[^1]);
        Assert.DoesNotContain(references, reference => reference.Contains("bad", StringComparison.Ordinal));

        var forward = MailCompose.ForwardSubject(original);
        Assert.StartsWith("Fwd: Plan", forward, StringComparison.Ordinal);
        Assert.DoesNotContain(forward, char.IsControl);
        Assert.Equal("Fwd: Plan", MailCompose.ForwardSubject(Original(("Subject", "Fwd: Plan"))));
    }

    [Fact]
    public void MessagesWithoutAMessageIdStillGetAReplyWithoutThreadingHeaders()
    {
        var reply = MailCompose.ForReply(Original(("From", "sender@example.test")), Owner, all: false);
        Assert.Empty(reply.Headers);
        Assert.Equal("Re:", reply.Subject);
    }

    [Theory]
    [InlineData("Projects", true)]
    [InlineData("Projects/2027", true)]
    [InlineData(" Projects", false)]
    [InlineData("Projects/", false)]
    [InlineData("Projects//2027", false)]
    [InlineData("", false)]
    public void LabelNamesFollowGmailNesting(string name, bool valid)
    {
        var request = new MailLabelCreateRequestDto(name);
        if (valid)
        {
            MailboxRules.Validate(request);
            return;
        }
        Assert.Equal(
            "invalid_mail_label",
            Assert.Throws<ApiErrorException>(() => MailboxRules.Validate(request)).Message
        );
    }

    [Theory]
    [InlineData("1")]
    [InlineData("0.2.13")]
    public void AttachmentPartsAreSelectedByTheirStablePartId(string part) =>
        Assert.Equal(part, MailboxRules.Part(part));

    [Theory]
    [InlineData("")]
    [InlineData("../1")]
    [InlineData("1.")]
    [InlineData("1234")]
    [InlineData("ANGjdJ8")]
    public void AttachmentIdsAndPathsAreNotPartIds(string part) =>
        Assert.Throws<ApiErrorException>(() => MailboxRules.Part(part));
}
