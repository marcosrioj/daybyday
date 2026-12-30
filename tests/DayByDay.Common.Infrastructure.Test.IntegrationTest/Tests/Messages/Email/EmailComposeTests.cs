using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Gmail;
using DayByDay.Models.Messages.Dtos.Email;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Email;

// Replies and forwards take addresses and threading from untrusted email headers.
public sealed class EmailComposeTests
{
    private const string User = "user@example.test";

    private static EmailContent Original(params (string Name, string Value)[] headers) =>
        EmailReading.Read(
            new GmailProvider(new HttpClient(), new GmailPush(new MessageTestSettings(), null)),
            new(
                "m1",
                "t1",
                ["INBOX"],
                "",
                "1797613200000",
                new EmailPart(
                    "text/plain",
                    "",
                    headers.Select(header => new EmailHeader(header.Name, header.Value)).ToArray(),
                    new EmailBody(null),
                    null
                )
            )
        );

    [Fact]
    public void RepliesGoToReplyToAndNeverToTheUser()
    {
        var original = Original(
            ("From", "Sender <sender@example.test>"),
            ("Reply-To", "team@example.test"),
            ("To", "User <USER@example.test>, colleague@example.test"),
            ("Cc", "cc@example.test, user@example.test"),
            ("Subject", "RE: Plan")
        );
        var reply = EmailCompose.Recipients(original, User, all: false);
        Assert.Equal(["team@example.test"], reply.To);
        Assert.Empty(reply.Cc);
        Assert.Equal("RE: Plan", EmailCompose.ReplySubject(original));

        var all = EmailCompose.Recipients(original, User, all: true);
        Assert.Equal(["team@example.test", "colleague@example.test"], all.To);
        Assert.Equal(["cc@example.test"], all.Cc);
    }

    [Fact]
    public void AReplyToTheUsersOwnMessageGoesToItsRecipients()
    {
        var original = Original(
            ("From", User),
            ("To", "first@example.test"),
            ("Cc", "second@example.test"),
            ("Subject", "Plan")
        );
        var reply = EmailCompose.Recipients(original, User, all: false);
        Assert.Equal(["first@example.test"], reply.To);
        Assert.Equal(["second@example.test"], reply.Cc);
        Assert.Equal("Re: Plan", EmailCompose.ReplySubject(original));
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
        var (to, cc) = EmailCompose.Recipients(original, User, all: true);
        var subject = EmailCompose.ReplySubject(original);
        // The sender chooses where replies go, as Reply-To allows. They cannot add a header or a Bcc.
        Assert.All(to.Concat(cc), address => Assert.True(EmailRules.IsAddress(address)));
        var raw = Encoding.UTF8.GetString(
            EmailMime.Build(
                Guid.NewGuid(),
                new("", EmailCompose.Answers(original), subject, User, [], to, cc, []),
                "Text.",
                []
            )
        );
        Assert.DoesNotContain("\r\nBcc:", raw);
        Assert.Equal(2, raw.Split("\r\nSubject:").Length);
        Assert.DoesNotContain(subject, char.IsControl);
        var headers = raw.Split("\r\n\r\n")[0]
            .Split("\r\n")
            .Select(line => line.Split(": ", 2))
            .ToDictionary(pair => pair[0], pair => pair[1]);
        Assert.Equal("<id-1@example.test>", headers["In-Reply-To"]);
        var references = headers["References"].Split(' ');
        Assert.Equal(20, references.Length);
        Assert.Equal("<id-1@example.test>", references[^1]);
        Assert.DoesNotContain(references, reference => reference.Contains("bad", StringComparison.Ordinal));

        var forward = EmailCompose.ForwardSubject(original);
        Assert.StartsWith("Fwd: Plan", forward, StringComparison.Ordinal);
        Assert.DoesNotContain(forward, char.IsControl);
        Assert.Equal("Fwd: Plan", EmailCompose.ForwardSubject(Original(("Subject", "Fwd: Plan"))));
    }

    [Fact]
    public void MessagesWithoutAMessageIdStillGetAReplyWithoutThreadingHeaders()
    {
        var original = Original(("From", "sender@example.test"));
        Assert.Equal("", EmailCompose.Answers(original));
        Assert.Equal("Re:", EmailCompose.ReplySubject(original));
        var raw = Encoding.UTF8.GetString(
            EmailMime.Build(
                Guid.NewGuid(),
                new("", "", "Re:", User, [], ["sender@example.test"], [], []),
                "Text.",
                []
            )
        );
        Assert.DoesNotContain("In-Reply-To", raw);
        Assert.DoesNotContain("References", raw);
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
        var request = new EmailLabelCreateRequestDto(name);
        if (valid)
        {
            MailboxRules.Validate(request);
            return;
        }
        Assert.Equal(
            "invalid_email_label",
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
