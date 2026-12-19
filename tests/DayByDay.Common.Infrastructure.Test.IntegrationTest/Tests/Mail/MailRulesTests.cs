using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

public sealed class MailRulesTests
{
    private static MailSendRequestDto Draft(params string[] to) =>
        new(to, "Sample subject", "Synthetic body.");

    [Fact]
    public void AcceptsBareAddressesAndOneOptionalLink()
    {
        var message = MailRules.Validate(
            Draft("first@example.test") with
            {
                Cc = ["second@example.test"],
                Bcc = ["third@example.test"],
                ListId = "sample",
                TaskId = "task-1",
            }
        );
        Assert.Equal(["first@example.test"], message.To);
        Assert.Equal(["second@example.test"], message.Cc);
        Assert.Equal(["third@example.test"], message.Bcc);
        Assert.Equal("Sample subject", message.Subject);
        MailRules.Validate(Draft("first@example.test") with { EventId = "event1" });
    }

    [Theory]
    [InlineData("Sample <first@example.test>")]
    [InlineData("first@example.test\r\nBcc: other@example.test")]
    [InlineData("first@example.test, other@example.test")]
    [InlineData("first@localhost")]
    [InlineData("not-an-address")]
    [InlineData("")]
    public void RejectsAnythingButOneBareAddress(string address)
    {
        Assert.Equal(
            "invalid_mail",
            Assert.Throws<ApiErrorException>(() => MailRules.Validate(Draft(address))).Message
        );
    }

    [Fact]
    public void RejectsUnsafeHeadersLargeMessagesAndAmbiguousLinks()
    {
        var valid = Draft("first@example.test");
        MailSendRequestDto[] invalid =
        [
            Draft(),
            valid with
            {
                Subject = "Line\nBreak",
            },
            valid with
            {
                Subject = " ",
            },
            valid with
            {
                Subject = new string('s', MailRules.MaxSubject + 1),
            },
            valid with
            {
                Body = new string('b', MailRules.MaxBody + 1),
            },
            valid with
            {
                Body = "nul\0",
            },
            valid with
            {
                Cc = ["FIRST@example.test"],
            },
            Draft(
                Enumerable.Range(0, MailRules.MaxRecipients + 1).Select(i => $"r{i}@example.test").ToArray()
            ),
            valid with
            {
                ListId = "sample",
            },
            valid with
            {
                TaskId = "task-1",
            },
            valid with
            {
                ListId = "sample",
                TaskId = "task-1",
                EventId = "event1",
            },
            valid with
            {
                EventId = "",
            },
        ];
        foreach (var request in invalid)
        {
            Assert.Throws<ApiErrorException>(() => MailRules.Validate(request));
        }
    }

    [Fact]
    public void SettingsNeedConcretePubSubNamesAListForTriageAndAKnownZone()
    {
        var valid = new MailSettingsRequestDto(
            "projects/sample-project/topics/daybyday-mail",
            "projects/sample-project/subscriptions/daybyday-push",
            "daybyday-push@sample-project.iam.gserviceaccount.com",
            true,
            "sample-list",
            "America/Vancouver"
        );
        MailRules.Validate(valid);
        MailRules.Validate(
            valid with
            {
                Topic = null,
                Subscription = null,
                ServiceAccount = null,
                TriageEnabled = false,
                TaskListId = null,
                Zone = "UTC",
            }
        );
        MailSettingsRequestDto[] invalid =
        [
            valid with
            {
                Topic = "daybyday-mail",
            },
            valid with
            {
                Subscription = "projects/sample-project/topics/daybyday-mail",
            },
            valid with
            {
                ServiceAccount = "owner@example.test",
            },
            valid with
            {
                TaskListId = "@default",
            },
            valid with
            {
                TaskListId = null,
            },
            valid with
            {
                Zone = "Mars/Base",
            },
            valid with
            {
                Zone = "",
            },
        ];
        foreach (var request in invalid)
        {
            Assert.Equal(
                "invalid_mail_settings",
                Assert.Throws<ApiErrorException>(() => MailRules.Validate(request)).Message
            );
        }
    }

    private static MailRules.Attachment[] Attach(params MailAttachmentDto[] files) =>
        MailRules.Validate(Draft("first@example.test") with { Attachments = files }).Attachments;

    private static string Rejected(params MailAttachmentDto[] files) =>
        Assert.Throws<ApiErrorException>(() => Attach(files)).Message;

    [Fact]
    public void AttachmentsTakeTextOrBase64AndInferTheirType()
    {
        var files = Attach(
            new("report.csv", Text: "name,total\nSample,2\n"),
            new("Agenda.ICS", Text: "BEGIN:VCALENDAR"),
            new("notes.sample", Text: "Plain text."),
            new("photo.sample", Base64: "AAEC\r\nAw=="),
            new(" Résumé du mois.pdf ", "Application/PDF", Base64: Convert.ToBase64String([1, 2, 3]))
        );
        Assert.Equal(
            [
                ("report.csv", "text/csv", true),
                ("Agenda.ICS", "text/calendar", true),
                ("notes.sample", "text/plain", true),
                ("photo.sample", "application/octet-stream", false),
                ("Résumé du mois.pdf", "application/pdf", false),
            ],
            files.Select(file => (file.FileName, file.ContentType, file.Text))
        );
        Assert.Equal("name,total\nSample,2\n"u8.ToArray(), files[0].Data);
        Assert.Equal([0, 1, 2, 3], files[3].Data);
        Assert.Empty(MailRules.Validate(Draft("first@example.test")).Attachments);
    }

    [Fact]
    public void AttachmentsRejectUnsafeNamesAmbiguousContentAndBlockedTypes()
    {
        MailAttachmentDto[] invalid =
        [
            new("both.txt", Text: "a", Base64: "YQ=="),
            new("neither.txt"),
            new("", Text: "a"),
            new("folder/report.txt", Text: "a"),
            new("folder\\report.txt", Text: "a"),
            new("quote\".txt", Text: "a"),
            new("line\r\nbreak.txt", Text: "a"),
            new("hidden.exe.", Text: "a"),
            new(new string('a', MailRules.MaxFileName + 1), Text: "a"),
            new("null.txt", Text: "a\0b"),
            new("broken.bin", Base64: "@@@"),
            new("typed.txt", "text/plain; charset=utf-8", Text: "a"),
            new("typed.txt", "text", Text: "a"),
        ];
        foreach (var file in invalid)
        {
            Assert.Equal("invalid_mail_attachment", Rejected(file));
        }
        var many = Enumerable
            .Range(0, MailLimits.MaxAttachments + 1)
            .Select(i => new MailAttachmentDto($"f{i}.txt", Text: "a"));
        Assert.Equal("invalid_mail_attachment", Rejected(many.ToArray()));
        foreach (var name in new[] { "Setup.EXE", "script.js", "module.mjs", "disk.iso", "tool.diagpkg" })
        {
            Assert.Equal("blocked_mail_attachment", Rejected(new MailAttachmentDto(name, Base64: "YQ==")));
        }
    }

    [Fact]
    public void AttachmentsShareOneSizeLimit()
    {
        var half = Convert.ToBase64String(new byte[MailLimits.MaxAttachmentBytes / 2]);
        Assert.Equal(2, Attach(new("a.bin", Base64: half), new("b.bin", Base64: half)).Length);

        var error = Assert.Throws<ApiErrorException>(() =>
            Attach(new("a.bin", Base64: half), new("b.bin", Base64: half), new("c.txt", Text: "a"))
        );
        Assert.Equal(("mail_attachments_too_large", 413), (error.Message, error.Status));
        var over = Convert.ToBase64String(new byte[MailLimits.MaxAttachmentBytes + 1]);
        Assert.Equal("mail_attachments_too_large", Rejected(new MailAttachmentDto("big.bin", Base64: over)));
        Assert.Equal(
            "mail_attachments_too_large",
            Rejected(
                new MailAttachmentDto("big.txt", Text: new string('é', MailLimits.MaxAttachmentBytes / 2 + 1))
            )
        );
    }
}
