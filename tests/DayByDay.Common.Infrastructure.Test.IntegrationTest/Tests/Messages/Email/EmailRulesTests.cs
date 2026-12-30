using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Email;

public sealed class EmailRulesTests
{
    private static EmailSendRequestDto Draft(params string[] to) =>
        new(to, "Sample subject", "Synthetic body.");

    [Fact]
    public void AcceptsBareAddresses()
    {
        var message = EmailRules.Validate(
            Draft("first@example.test") with
            {
                Cc = ["second@example.test"],
                Bcc = ["third@example.test"],
            }
        );
        Assert.Equal(["first@example.test"], message.To);
        Assert.Equal(["second@example.test"], message.Cc);
        Assert.Equal(["third@example.test"], message.Bcc);
        Assert.Equal("Sample subject", message.Subject);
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
            "invalid_message",
            Assert.Throws<ApiErrorException>(() => EmailRules.Validate(Draft(address))).Message
        );
    }

    [Fact]
    public void RejectsUnsafeHeadersAndLargeMessages()
    {
        var valid = Draft("first@example.test");
        EmailSendRequestDto[] invalid =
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
                Subject = new string('s', EmailRules.MaxSubject + 1),
            },
            valid with
            {
                Body = new string('b', EmailRules.MaxBody + 1),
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
                Enumerable.Range(0, EmailRules.MaxRecipients + 1).Select(i => $"r{i}@example.test").ToArray()
            ),
        ];
        foreach (var request in invalid)
        {
            Assert.Throws<ApiErrorException>(() => EmailRules.Validate(request));
        }
    }

    // An assistant can correct a request only when the answer says which field broke which rule.
    [Fact]
    public void EachRuleNamesItsFieldAndWhatItAllows()
    {
        var mail = Draft("first@example.test");
        var over = Convert.ToBase64String(new byte[EmailLimits.MaxAttachmentBytes + 1]);
        (Action Check, string Field, string Rule)[] cases =
        [
            (() => EmailRules.Validate(Draft()), "to", "at least one recipient"),
            (() => EmailRules.Validate(Draft("Ana <ana@example.test>")), "to", "bare email addresses"),
            (() => EmailRules.Validate(mail with { Cc = ["no address"] }), "cc", "bare email addresses"),
            (() => EmailRules.Validate(mail with { Bcc = ["no address"] }), "bcc", "bare email addresses"),
            (() => EmailRules.Validate(mail with { Cc = ["first@example.test"] }), "to", "each one once"),
            (() => EmailRules.Validate(mail with { Subject = "" }), "subject", "1 to 250"),
            (() => EmailRules.Validate(mail with { Body = "nul\0" }), "body", "at most 16000"),
            (() => Attach(new EmailAttachmentDto("neither.txt")), "attachments", "either text or base64"),
            (() => Attach(new EmailAttachmentDto("a.bin", Base64: "@@@")), "attachments", "standard base64"),
            (
                () => Attach(new EmailAttachmentDto("a.exe", Base64: "YQ==")),
                "attachments",
                "blocks this file"
            ),
            (() => Attach(new EmailAttachmentDto("a.bin", Base64: over)), "attachments", "17 MiB"),
            (() => MailboxRules.Validate(new EmailSearchRequestDto(Query: "a\nb")), "query", "at most 500"),
            (
                () => MailboxRules.Validate(new EmailSearchRequestDto(LabelIds: ["a b"])),
                "labelIds",
                "at most 20"
            ),
            (
                () => MailboxRules.Validate(new EmailSearchRequestDto(PageToken: "a b")),
                "pageToken",
                "previous"
            ),
            (() => MailboxRules.Validate(new EmailDraftSearchRequestDto(Limit: 0)), "limit", "Use 1 to 50"),
            (() => MailboxRules.RemoteId("../m1"), "remoteId", "messages_search returned"),
            (() => MailboxRules.ThreadId(""), "remoteThreadId", "messages_search returned"),
            (() => MailboxRules.DraftId("../r-7"), "remoteDraftId", "messages_drafts_list returned"),
            (() => MailboxRules.Part("../1"), "partId", "messages_get returned"),
            (
                () => MailboxRules.Validate(new EmailDraftRequestDto("A", "B", ReplyToRemoteId: "m1")),
                "subject",
                "Leave it out"
            ),
            (
                () => MailboxRules.Validate(new EmailDraftRequestDto("A", ReplyToRemoteId: "../m1")),
                "replyToRemoteId",
                "messages_search returned"
            ),
            (
                () =>
                    MailboxRules.Validate(
                        new EmailDraftRequestDto("A", ReplyToId: Guid.NewGuid(), ReplyToRemoteId: "m1")
                    ),
                "replyToId",
                "or by replyToRemoteId"
            ),
            (
                () => MailboxRules.Validate(new EmailDraftRequestDto("A", "B", ReplyAll: true)),
                "replyAll",
                "answers a message"
            ),
            (
                () => MailboxRules.Validate(new EmailModifyRequestDto(Read: true)),
                "remoteIds",
                "one remoteThreadId"
            ),
            (
                () => MailboxRules.Validate(new EmailModifyRequestDto(RemoteIds: ["m1", "m1"], Read: true)),
                "remoteIds",
                "each message once"
            ),
            (
                () =>
                    MailboxRules.Validate(
                        new EmailModifyRequestDto(RemoteIds: ["m1"], AddLabelIds: ["TRASH"])
                    ),
                "addLabelIds",
                "none of DRAFT, SENT, TRASH, CHAT"
            ),
            (() => MailboxRules.Validate(new EmailTrashRequestDto(true)), "remoteId", "either remoteId or"),
            (() => MailboxRules.Validate(new EmailLabelCreateRequestDto(" A")), "name", "1 to 225"),
            (
                () => MailboxRules.Validate(new EmailLabelCreateRequestDto("A", LabelListVisibility: "on")),
                "labelListVisibility",
                "labelHide"
            ),
            (
                () => MailboxRules.Validate(new EmailLabelCreateRequestDto("A", MessageListVisibility: "on")),
                "messageListVisibility",
                "show or hide"
            ),
            (
                () => MailboxRules.Validate(new EmailLabelCreateRequestDto("A", TextColor: "#000000")),
                "backgroundColor",
                "textColor together"
            ),
            (() => MailboxRules.Validate(new EmailLabelUpdateRequestDto()), "label", "at least one field"),
        ];
        Assert.All(cases, item =>
        {
            var error = ApiErrorCatalog.Describe(Assert.Throws<ApiErrorException>(item.Check));
            Assert.Equal(
                (ApiErrorCatalog.ValidationError, item.Field),
                (error.Code, error.Details!["field"])
            );
            Assert.Contains(item.Rule, error.Message);
        });
    }

    private static EmailRules.Attachment[] Attach(params EmailAttachmentDto[] files) =>
        EmailRules
            .Validate(Draft("first@example.test") with { Attachments = files })
            .Attachments.Select(upload => upload.File!)
            .ToArray();

    private static string Rejected(params EmailAttachmentDto[] files) =>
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
        Assert.Empty(EmailRules.Validate(Draft("first@example.test")).Attachments);
    }

    [Fact]
    public void AttachmentsRejectUnsafeNamesAmbiguousContentAndBlockedTypes()
    {
        EmailAttachmentDto[] invalid =
        [
            new("both.txt", Text: "a", Base64: "YQ=="),
            new("neither.txt"),
            new("", Text: "a"),
            new("folder/report.txt", Text: "a"),
            new("folder\\report.txt", Text: "a"),
            new("quote\".txt", Text: "a"),
            new("line\r\nbreak.txt", Text: "a"),
            new("hidden.exe.", Text: "a"),
            new(new string('a', EmailRules.MaxFileName + 1), Text: "a"),
            new("null.txt", Text: "a\0b"),
            new("broken.bin", Base64: "@@@"),
            new("typed.txt", "text/plain; charset=utf-8", Text: "a"),
            new("typed.txt", "text", Text: "a"),
            new("both.txt", Text: "a", AttachmentId: "one"),
            new(AttachmentId: "one", RemoteId: "m1", PartId: "1"),
            new(AttachmentId: "one", FileId: Guid.NewGuid()),
            new(FileId: Guid.NewGuid(), Text: "a"),
            new(RemoteId: "m1"),
            new(PartId: "1"),
            new("folder/report.txt", AttachmentId: "one"),
            new(ContentType: "text", AttachmentId: "one"),
        ];
        foreach (var file in invalid)
        {
            Assert.Equal("invalid_email_attachment", Rejected(file));
        }
        var many = Enumerable
            .Range(0, EmailLimits.MaxAttachments + 1)
            .Select(i => new EmailAttachmentDto($"f{i}.txt", Text: "a"));
        Assert.Equal("email_attachments_too_large", Rejected(many.ToArray()));
        foreach (var name in new[] { "Setup.EXE", "script.js", "module.mjs", "disk.iso", "tool.diagpkg" })
        {
            Assert.Equal("blocked_email_attachment", Rejected(new EmailAttachmentDto(name, Base64: "YQ==")));
        }
    }

    [Fact]
    public void AnAdminCanRaiseTheLimitsUpToTheHighestOnes()
    {
        var files = Variables.Find(Variables.EmailFiles)!;
        var size = Variables.Find(Variables.EmailFilesMib)!;
        Assert.Equal(("10", "10"), (files.Default, size.Default));
        Assert.Equal(EmailLimits.MaxAttachments, files.Max);
        Assert.Equal(EmailLimits.MaxAttachmentBytes, size.Max * 1024 * 1024);
    }

    [Fact]
    public void ASavedFileIsNamedByWhereItIs()
    {
        var here = Guid.NewGuid();
        var uploads = EmailRules
            .Validate(
                Draft("first@example.test") with
                {
                    Attachments =
                    [
                        new(AttachmentId: "one"),
                        new(" plan.pdf ", "Application/PDF", RemoteId: "m1", PartId: "1.2"),
                        new(FileId: here),
                    ],
                }
            )
            .Attachments;
        Assert.All(uploads, upload => Assert.Null(upload.File));
        Assert.Equal(
            [
                new EmailRules.SavedFile("one", null, null, null, null, null),
                new EmailRules.SavedFile(null, null, "m1", "1.2", "plan.pdf", "application/pdf"),
                new EmailRules.SavedFile(null, here, null, null, null, null),
            ],
            uploads.Select(upload => upload.Saved!)
        );
        Assert.Equal("invalid_message", Rejected(new EmailAttachmentDto(RemoteId: "../m1", PartId: "1")));
        Assert.Equal("invalid_message", Rejected(new EmailAttachmentDto(RemoteId: "m1", PartId: "../1")));
        Assert.Equal(
            "blocked_email_attachment",
            Rejected(new EmailAttachmentDto("a.exe", AttachmentId: "one"))
        );
    }

    [Fact]
    public void AttachmentsShareOneSizeLimit()
    {
        var half = Convert.ToBase64String(new byte[EmailLimits.MaxAttachmentBytes / 2]);
        Assert.Equal(2, Attach(new("a.bin", Base64: half), new("b.bin", Base64: half)).Length);

        var error = Assert.Throws<ApiErrorException>(() =>
            Attach(new("a.bin", Base64: half), new("b.bin", Base64: half), new("c.txt", Text: "a"))
        );
        Assert.Equal(("email_attachments_too_large", 413), (error.Message, error.Status));
        var over = Convert.ToBase64String(new byte[EmailLimits.MaxAttachmentBytes + 1]);
        Assert.Equal(
            "email_attachments_too_large",
            Rejected(new EmailAttachmentDto("big.bin", Base64: over))
        );
        Assert.Equal(
            "email_attachments_too_large",
            Rejected(
                new EmailAttachmentDto(
                    "big.txt",
                    Text: new string('é', EmailLimits.MaxAttachmentBytes / 2 + 1)
                )
            )
        );
    }

    // ---- what a mail server says about a message ----

    // The report has one block for each recipient. While nothing in it failed, the server still tries.
    [Theory]
    [InlineData("Delivery Status Notification (Delay)", null, true)]
    [InlineData("Delivery Status Notification (Failure)", null, false)]
    [InlineData("Undeliverable: Lunch", null, false)]
    [InlineData(
        "Returned mail",
        "Reporting-MTA: dns; mx.example.test\r\n\r\nFinal-Recipient: rfc822; a@example.test\r\nAction: delayed\r\nStatus: 4.4.1",
        true
    )]
    [InlineData("Delay", "Final-Recipient: rfc822; a@example.test\r\nAction: failed\r\nStatus: 5.1.1", false)]
    [InlineData("Returned mail", "Action: Delayed\n\nAction: failed", false)]
    public void AServerThatStillTriesHasNotFailed(string subject, string? report, bool delay)
    {
        EmailHeader[] headers =
        [
            new("Subject", subject),
            new("Content-Type", "multipart/report; report-type=delivery-status; boundary=\"x\""),
        ];
        var text = new EmailPart(
            "text/plain",
            "",
            null,
            Body("Action: failed, says the text for people."),
            null
        );
        // The report itself holds the lines, or a part below it.
        var forms =
            report == null
                ? new[] { text }
                :
                [
                    new EmailPart("message/delivery-status", "", null, Body(report), null),
                    new EmailPart(
                        "message/delivery-status",
                        "",
                        null,
                        null,
                        [new("text/plain", "", null, Body(report), null)]
                    ),
                ];
        foreach (var form in forms)
        {
            var message = new EmailPart("multipart/report", "", headers, null, [text, form]);
            Assert.Equal(EmailEntry.Bounce, NatureRules.Of(message));
            Assert.Equal(delay, NatureRules.IsDelay(message));
        }

        static EmailBody Body(string words) =>
            new(Base64UrlEncoder.Encode(System.Text.Encoding.UTF8.GetBytes(words)));
    }

    // Everybody who gets a message may read a command in it, so only the ones that nobody else gets count.
    [Theory]
    [InlineData("ana@example.test", "", "", true)]
    [InlineData("ANA@example.test", "ana@example.test", "", true)]
    [InlineData("", "", "ana@example.test", true)]
    [InlineData("ana@example.test", "sam@example.test", "", false)]
    [InlineData("ana@example.test", "", "sam@example.test", false)]
    [InlineData("sam@example.test", "", "", false)]
    [InlineData("", "", "", false)]
    public void AMessageToOneselfHasNoOtherRecipient(string to, string cc, string bcc, bool own) =>
        Assert.Equal(
            own,
            IntakeRules.IsToSelf(new("", "", "", "", [], List(to), List(cc), List(bcc)), "ana@example.test")
        );

    private static string[] List(string address) => address.Length == 0 ? [] : [address];
}
