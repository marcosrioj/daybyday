using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Security.Common.Domain;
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

    // An assistant can correct a request only when the answer says which field broke which rule.
    [Fact]
    public void EachRuleNamesItsFieldAndWhatItAllows()
    {
        var mail = Draft("first@example.test");
        var over = Convert.ToBase64String(new byte[MailLimits.MaxAttachmentBytes + 1]);
        (Action Check, string Field, string Rule)[] cases =
        [
            (() => MailRules.Validate(Draft()), "to", "at least one recipient"),
            (() => MailRules.Validate(Draft("Ana <ana@example.test>")), "to", "bare email addresses"),
            (() => MailRules.Validate(mail with { Cc = ["no address"] }), "cc", "bare email addresses"),
            (() => MailRules.Validate(mail with { Bcc = ["no address"] }), "bcc", "bare email addresses"),
            (() => MailRules.Validate(mail with { Cc = ["first@example.test"] }), "to", "each one once"),
            (() => MailRules.Validate(mail with { Subject = "" }), "subject", "1 to 250"),
            (() => MailRules.Validate(mail with { Body = "nul\0" }), "body", "at most 16000"),
            (() => MailRules.Validate(mail with { TaskId = "task-1" }), "taskId", "with its listId"),
            (() => Attach(new MailAttachmentDto("neither.txt")), "attachments", "either text or base64"),
            (() => Attach(new MailAttachmentDto("a.bin", Base64: "@@@")), "attachments", "standard base64"),
            (() => Attach(new MailAttachmentDto("a.exe", Base64: "YQ==")), "attachments", "blocks this file"),
            (() => Attach(new MailAttachmentDto("a.bin", Base64: over)), "attachments", "17 MiB"),
            (() => MailboxRules.Validate(new MailSearchRequestDto("a\nb")), "query", "at most 500"),
            (
                () => MailboxRules.Validate(new MailSearchRequestDto(LabelIds: ["a b"])),
                "labelIds",
                "at most 20"
            ),
            (
                () => MailboxRules.Validate(new MailSearchRequestDto(PageToken: "a b")),
                "pageToken",
                "previous"
            ),
            (() => MailboxRules.Validate(new MailDraftSearchRequestDto(Limit: 0)), "limit", "Use 1 to 50"),
            (() => MailboxRules.MessageId("../m1"), "messageId", "from mail_search"),
            (() => MailboxRules.ThreadId(""), "threadId", "from mail_search"),
            (() => MailboxRules.DraftId("../r-7"), "draftId", "from mail_drafts_list"),
            (() => MailboxRules.Part("../1"), "partId", "from mail_get"),
            (
                () => MailboxRules.Validate(new MailDraftCreateRequestDto("A", "B", ReplyToMessageId: "m1")),
                "subject",
                "Leave it out"
            ),
            (
                () => MailboxRules.Validate(new MailDraftCreateRequestDto("A", ReplyToMessageId: "../m1")),
                "replyToMessageId",
                "from mail_search"
            ),
            (() => MailboxRules.Validate(new MailModifyRequestDto(Read: true)), "messageIds", "one threadId"),
            (
                () => MailboxRules.Validate(new MailModifyRequestDto(["m1", "m1"], Read: true)),
                "messageIds",
                "each message once"
            ),
            (
                () => MailboxRules.Validate(new MailModifyRequestDto(["m1"], AddLabelIds: ["TRASH"])),
                "addLabelIds",
                "none of DRAFT, SENT, TRASH, CHAT"
            ),
            (() => MailboxRules.Validate(new MailTrashRequestDto(true)), "messageId", "either messageId or"),
            (() => MailboxRules.Validate(new MailLabelCreateRequestDto(" A")), "name", "1 to 225"),
            (
                () => MailboxRules.Validate(new MailLabelCreateRequestDto("A", LabelListVisibility: "on")),
                "labelListVisibility",
                "labelHide"
            ),
            (
                () => MailboxRules.Validate(new MailLabelCreateRequestDto("A", MessageListVisibility: "on")),
                "messageListVisibility",
                "show or hide"
            ),
            (
                () => MailboxRules.Validate(new MailLabelCreateRequestDto("A", TextColor: "#000000")),
                "backgroundColor",
                "textColor together"
            ),
            (() => MailboxRules.Validate(new MailLabelUpdateRequestDto()), "label", "at least one field"),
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

    [Fact]
    public void SettingsNeedAListForTriageAndAKnownZone()
    {
        var valid = new MailSettingsRequestDto(true, "sample-list", "America/Vancouver");
        MailRules.Validate(valid);
        MailRules.Validate(valid with { TriageEnabled = false, TaskListId = null, Zone = "UTC" });
        MailSettingsRequestDto[] invalid =
        [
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
        MailRules
            .Validate(Draft("first@example.test") with { Attachments = files })
            .Attachments.Select(upload => upload.File!)
            .ToArray();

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
            new("both.txt", Text: "a", AttachmentId: "one"),
            new(AttachmentId: "one", MessageId: "m1", PartId: "1"),
            new(MessageId: "m1"),
            new(PartId: "1"),
            new("folder/report.txt", AttachmentId: "one"),
            new(ContentType: "text", AttachmentId: "one"),
        ];
        foreach (var file in invalid)
        {
            Assert.Equal("invalid_mail_attachment", Rejected(file));
        }
        var many = Enumerable
            .Range(0, MailLimits.MaxAttachments + 1)
            .Select(i => new MailAttachmentDto($"f{i}.txt", Text: "a"));
        Assert.Equal("mail_attachments_too_large", Rejected(many.ToArray()));
        foreach (var name in new[] { "Setup.EXE", "script.js", "module.mjs", "disk.iso", "tool.diagpkg" })
        {
            Assert.Equal("blocked_mail_attachment", Rejected(new MailAttachmentDto(name, Base64: "YQ==")));
        }
    }

    [Fact]
    public void AnAdminCanRaiseTheLimitsUpToTheHighestOnes()
    {
        var files = Variables.Find(Variables.MailFiles)!;
        var size = Variables.Find(Variables.MailFilesMib)!;
        Assert.Equal(("10", "10"), (files.Default, size.Default));
        Assert.Equal(MailLimits.MaxAttachments, files.Max);
        Assert.Equal(MailLimits.MaxAttachmentBytes, size.Max * 1024 * 1024);
    }

    [Fact]
    public void ASavedFileIsNamedByWhereItIs()
    {
        var uploads = MailRules
            .Validate(
                Draft("first@example.test") with
                {
                    Attachments =
                    [
                        new(AttachmentId: "one"),
                        new(" plan.pdf ", "Application/PDF", MessageId: "m1", PartId: "1.2"),
                    ],
                }
            )
            .Attachments;
        Assert.All(uploads, upload => Assert.Null(upload.File));
        Assert.Equal(
            [
                new MailRules.SavedFile("one", null, null, null, null),
                new MailRules.SavedFile(null, "m1", "1.2", "plan.pdf", "application/pdf"),
            ],
            uploads.Select(upload => upload.Saved!)
        );
        Assert.Equal("invalid_mail", Rejected(new MailAttachmentDto(MessageId: "../m1", PartId: "1")));
        Assert.Equal("invalid_mail", Rejected(new MailAttachmentDto(MessageId: "m1", PartId: "../1")));
        Assert.Equal(
            "blocked_mail_attachment",
            Rejected(new MailAttachmentDto("a.exe", AttachmentId: "one"))
        );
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
