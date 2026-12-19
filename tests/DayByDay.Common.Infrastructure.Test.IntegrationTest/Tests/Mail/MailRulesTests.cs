using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.BusinessRules;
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
}
