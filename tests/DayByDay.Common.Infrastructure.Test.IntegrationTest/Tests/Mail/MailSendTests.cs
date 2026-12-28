using System.Text;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Extensions;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

public sealed class MailSendTests : IDisposable
{
    private static readonly Guid Someone = Guid.NewGuid();
    private readonly MemoryDocuments documents = new();
    private readonly GmailFake gmail = new();
    private readonly ChangeLogFake log = new();
    private readonly PlannerFake planner = new();
    private readonly ServiceProvider services;
    private readonly IMailService service;
    private HttpRequestMessage? upload;
    private byte[] uploaded = [];

    public MailSendTests()
    {
        services = new ServiceCollection()
            .AddMessageBusiness()
            .AddSingleton<IUserDocuments>(documents)
            .AddSingleton(new MailStore(documents, Someone))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IHttpClientFactory>(gmail)
            .AddSingleton<IMailCredentials>(new MailCredentials())
            .AddSingleton<IOpenAiService>(new OpenAiFake())
            .AddSingleton<ITasksService>(planner)
            .AddSingleton<ICalendarService>(planner)
            .AddSingleton<IAttachmentService>(new AttachmentsFake())
            .AddSingleton<IActivityService>(new ActivityFake())
            .AddSingleton<IChangeLog>(log)
            .BuildServiceProvider();
        service = services.CreateScope().ServiceProvider.GetRequiredService<IMailService>();
        gmail.Other = request =>
        {
            upload = request;
            uploaded = request.Content!.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            return GmailFake.Reply(new { id = "msg1", threadId = "thread1" });
        };
    }

    public void Dispose()
    {
        services.Dispose();
    }

    [Fact]
    public async Task AttachmentsAreUploadedInOneMessageAndRecordedWithoutContent()
    {
        var pdf = new byte[] { 37, 80, 68, 70, 45, 49, 46, 55 };
        var request = new MailSendRequestDto(
            ["recipient@example.test"],
            "Sample report",
            "See the attached files.",
            Attachments:
            [
                new("report.csv", Text: "name,total\nSample,2\n"),
                new("Résumé.pdf", Base64: Convert.ToBase64String(pdf)),
            ]
        );

        Assert.Equal("msg1", await service.SendMessage(request, default));

        Assert.Equal(["POST /upload/messages/send"], gmail.Calls);
        Assert.Equal(
            "https://gmail.googleapis.com/upload/gmail/v1/users/me/messages/send?uploadType=media&fields=id,threadId",
            upload!.RequestUri!.ToString()
        );
        Assert.Equal("message/rfc822", upload.Content!.Headers.ContentType!.MediaType);
        var raw = Encoding.ASCII.GetString(uploaded);
        Assert.StartsWith(
            "From: user@example.test\r\nTo: recipient@example.test\r\n",
            raw,
            StringComparison.Ordinal
        );
        Assert.Contains("Content-Type: multipart/mixed;", raw);
        Assert.Contains(Convert.ToBase64String("name,total\nSample,2\n"u8.ToArray()), raw);
        Assert.Contains(Convert.ToBase64String(pdf), raw);

        var (action, target, changes) = Assert.Single(log.Records);
        Assert.Equal(("mail_send", "mail"), (action, target));
        var fields = changes.ToDictionary(change => change.Field, change => change.After);
        Assert.Equal(
            "report.csv (text/csv, 20 bytes); Résumé.pdf (application/pdf, 8 bytes)",
            fields["Attachments"]
        );
        Assert.Equal("msg1", fields["Email message"]);
        Assert.DoesNotContain(changes, change =>
            change.After?.Contains("name,total", StringComparison.Ordinal) == true
        );
    }

    [Fact]
    public async Task ARejectedAttachmentSendsNothing()
    {
        var request = new MailSendRequestDto(
            ["recipient@example.test"],
            "Sample",
            "Synthetic.",
            Attachments: [new("setup.exe", Base64: "TVo=")]
        );
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => service.SendMessage(request, default));
        Assert.Equal("blocked_mail_attachment", error.Message);
        Assert.Empty(gmail.Calls);
        Assert.Empty(log.Records);
    }
}
