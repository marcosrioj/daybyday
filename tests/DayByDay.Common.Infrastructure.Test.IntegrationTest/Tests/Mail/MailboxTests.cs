using System.Net;
using System.Text;
using System.Text.Json;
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
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

// Search, read, reply, forward, drafts, labels, stars, archive, Trash and read status against synthetic Gmail.
public sealed class MailboxTests : IDisposable
{
    private const string Original = "Could we review the quarterly plan?\nThe file is attached.";
    private const string Csv = "name,total\nSample,2\n";
    private static readonly Guid Someone = Guid.NewGuid();
    private readonly MemoryDocuments documents = new();
    private readonly GmailFake gmail = new();
    private readonly AttachmentsFake files = new();
    private readonly Dictionary<string, string> admin = [];
    private readonly ChangeLogFake log = new();
    private readonly MailCredentials credentials = new() { Modify = true };
    private readonly List<(string Method, string Url, string Type, byte[] Body)> requests = [];
    private readonly Dictionary<string, Func<HttpResponseMessage>> routes = [];
    private readonly ServiceProvider services;
    private readonly IMailService service;

    public MailboxTests()
    {
        var planner = new PlannerFake();
        services = new ServiceCollection()
            .AddMessageBusiness()
            .AddSingleton<IVariables>(new EnvironmentVariables(admin.GetValueOrDefault))
            .AddSingleton<IUserDocuments>(documents)
            .AddSingleton(new MailStore(documents, Someone))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IHttpClientFactory>(gmail)
            .AddSingleton<IMailCredentials>(credentials)
            .AddSingleton<IOpenAiService>(new OpenAiFake())
            .AddSingleton<ITasksService>(planner)
            .AddSingleton<ICalendarService>(planner)
            .AddSingleton<IAttachmentService>(files)
            .AddSingleton<IActivityService>(new ActivityFake())
            .AddSingleton<IChangeLog>(log)
            .BuildServiceProvider();
        service = services.CreateScope().ServiceProvider.GetRequiredService<IMailService>();
        gmail.Messages["m1"] = Full("m1");
        gmail.Messages["m1/attachments/att-1"] = new { data = Url(Csv), size = Csv.Length };
        gmail.Other = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            path = path.StartsWith("/upload/", StringComparison.Ordinal)
                ? "/upload" + path["/upload/gmail/v1/users/me".Length..]
                : path["/gmail/v1/users/me".Length..];
            requests.Add(
                (
                    request.Method.Method,
                    request.RequestUri.PathAndQuery,
                    request.Content?.Headers.ContentType?.ToString() ?? "",
                    request.Content?.ReadAsByteArrayAsync().GetAwaiter().GetResult() ?? []
                )
            );
            return routes.TryGetValue($"{request.Method} {path}", out var route)
                ? route()
                : new HttpResponseMessage(HttpStatusCode.InternalServerError);
        };
    }

    public void Dispose()
    {
        services.Dispose();
    }

    [Fact]
    public async Task SearchReadsHeadersOnlyAndSkipsMessagesRemovedMeanwhile()
    {
        routes["GET /messages"] = () =>
            GmailFake.Reply(
                new
                {
                    messages = new[]
                    {
                        new { id = "m1", threadId = "threadm1" },
                        new { id = "gone1", threadId = "t9" },
                    },
                    nextPageToken = "next-page_1",
                    resultSizeEstimate = 2,
                }
            );

        var page = await service.Search(
            new MailSearchRequestDto("from:sender@example.test has:attachment", ["INBOX"], Limit: 5),
            default
        );

        var summary = Assert.Single(page.Messages);
        Assert.Equal(("m1", "threadm1", "Quarterly plan"), (summary.Id, summary.ThreadId, summary.Subject));
        Assert.Equal("Sender <sender@example.test>", summary.From);
        Assert.True(summary.Unread);
        Assert.False(summary.Starred);
        Assert.Equal(("next-page_1", 2), (page.NextPageToken, page.ResultSizeEstimate));
        var list = QueryHelpers.ParseQuery(
            new Uri("https://gmail.googleapis.com" + Assert.Single(requests).Url).Query
        );
        Assert.Equal("5", list["maxResults"]);
        Assert.Equal("INBOX", list["labelIds"]);
        Assert.Equal("from:sender@example.test has:attachment", list["q"]);
        Assert.False(list.ContainsKey("includeSpamTrash"));
        Assert.Contains("GET /messages/gone1", gmail.Calls);
        Assert.Empty(log.Records);

        await Rejected("invalid_page", () => service.Search(new(Limit: 51), default));
        await Rejected("invalid_mail", () => service.Search(new("subject:\u0007"), default));
        await Rejected("invalid_mail", () => service.Search(new(PageToken: "bad token"), default));
    }

    [Fact]
    public async Task AMessageListsItsFilesByStablePartAndReturnsTheirContent()
    {
        var message = await service.GetMessage("m1", default);
        Assert.Equal(Original, message.Body);
        Assert.Equal(("Sender <sender@example.test>", "cc@example.test"), (message.From, message.Cc));
        var file = Assert.Single(message.Attachments);
        Assert.Equal(
            ("1", "plan.csv", "text/csv", (long)Csv.Length),
            (file.PartId, file.FileName, file.ContentType, file.Size)
        );

        var content = await service.GetAttachment("m1", "1", default);
        Assert.Equal(Csv, content.Text);
        Assert.Null(content.Base64);
        Assert.Contains("GET /messages/m1/attachments/att-1", gmail.Calls);

        await Rejected("mail_missing", () => service.GetAttachment("m1", "9", default));
        await Rejected("invalid_mail", () => service.GetAttachment("m1", "../1", default));
        await Rejected("invalid_mail", () => service.GetMessage("m1/attachments", default));
        Assert.Empty(log.Records);
    }

    [Fact]
    public async Task ReplyAllJoinsTheConversationQuotesTheOriginalAndLinksTheTask()
    {
        routes["POST /upload/messages/send"] = () =>
            GmailFake.Reply(new { id = "sent1", threadId = "threadm1" });

        var id = await service.Reply(
            new MailReplyRequestDto(
                "m1",
                "Thursday works.",
                ReplyAll: true,
                ListId: "list-1",
                TaskId: "task-1"
            ),
            default
        );

        Assert.Equal("sent1", id);
        var upload = Assert.Single(requests);
        Assert.Contains("uploadType=multipart", upload.Url);
        Assert.StartsWith("multipart/related", upload.Type);
        var raw = Encoding.UTF8.GetString(upload.Body);
        Assert.Contains("{\"threadId\":\"threadm1\"}", raw);
        Assert.Contains("To: sender@example.test, colleague@example.test\r\n", raw);
        Assert.Contains("Cc: cc@example.test\r\n", raw);
        Assert.DoesNotContain("user@example.test,", raw);
        Assert.Contains("Subject: Re: Quarterly plan\r\n", raw);
        Assert.Contains("In-Reply-To: <original-1@example.test>\r\n", raw);
        Assert.Contains("References: <earlier@example.test> <original-1@example.test>\r\n", raw);
        var text = Text(raw);
        Assert.StartsWith("Thursday works.\n\nOn ", text, StringComparison.Ordinal);
        Assert.Contains("> Could we review the quarterly plan?\n", text);

        var (action, target, changes) = Assert.Single(log.Records);
        Assert.Equal(("mail_reply", "list=list-1 task=task-1"), (action, target));
        var fields = changes.ToDictionary(change => change.Field, change => change.After);
        Assert.Equal("Sample task", fields["Linked task"]);
        Assert.Equal("m1", fields["In reply to"]);
        Assert.Equal("Thursday works.", fields["Body"]);
        Assert.DoesNotContain(changes, change => change.After?.Contains("quarterly plan?") == true);
    }

    [Fact]
    public async Task ForwardCopiesTheOriginalFilesIntoANewConversation()
    {
        routes["POST /upload/messages/send"] = () =>
            GmailFake.Reply(new { id = "sent2", threadId = "thread2" });

        await service.Forward(
            new MailForwardRequestDto("m1", ["next@example.test"], "For your review.", EventId: "event1"),
            default
        );

        var upload = Assert.Single(requests);
        Assert.Contains("uploadType=media", upload.Url);
        var raw = Encoding.UTF8.GetString(upload.Body);
        Assert.DoesNotContain("threadId", raw);
        Assert.Contains("Subject: Fwd: Quarterly plan\r\n", raw);
        Assert.DoesNotContain("In-Reply-To", raw);
        Assert.Contains("plan.csv", raw);
        Assert.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes(Csv)), raw);
        Assert.Contains(
            "---------- Forwarded message ---------\nFrom: Sender <sender@example.test>\n",
            Text(raw)
        );

        var (action, target, changes) = Assert.Single(log.Records);
        Assert.Equal(("mail_forward", "primary event=event1"), (action, target));
        var fields = changes.ToDictionary(change => change.Field, change => change.After);
        Assert.Equal("plan.csv (text/csv, 20 bytes)", fields["Attachments"]);
        Assert.Equal(("m1", "Sample event"), (fields["Forwarded message"], fields["Linked event"]));
    }

    [Fact]
    public async Task SavedFilesAreSentWithTheNewOnesInTheOrderAsked()
    {
        routes["POST /upload/messages/send"] = () =>
            GmailFake.Reply(new { id = "sent5", threadId = "thread5" });
        files.Files["resume"] = ("Résumé.pdf", "application/octet-stream", [37, 80, 68, 70]);
        files.Files["notes"] = ("notes.md", "text/markdown; charset=utf-8", "Olá"u8.ToArray());

        await service.SendMessage(
            new(
                ["next@example.test"],
                "Files",
                "See the files.",
                Attachments:
                [
                    new(AttachmentId: "resume"),
                    new("new.txt", Text: "New."),
                    new("renamed.csv", MessageId: "m1", PartId: "1"),
                    new(AttachmentId: "notes"),
                ]
            ),
            default
        );

        var raw = Encoding.UTF8.GetString(Assert.Single(requests).Body);
        Assert.Contains("JVBERg==", raw);
        Assert.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes(Csv)), raw);
        Assert.Contains("Content-Type: text/markdown; charset=\"UTF-8\";", raw);
        var (_, _, changes) = Assert.Single(log.Records);
        Assert.Equal(
            "Résumé.pdf (application/pdf, 4 bytes); new.txt (text/plain, 4 bytes); renamed.csv (text/csv, 20 bytes); notes.md (text/markdown, 4 bytes)",
            changes.Single(change => change.Field == "Attachments").After
        );
    }

    [Fact]
    public async Task AReplyAndAForwardTakeSavedFiles()
    {
        routes["POST /upload/messages/send"] = () =>
            GmailFake.Reply(new { id = "sent6", threadId = "threadm1" });
        files.Files["resume"] = ("resume.pdf", "application/pdf", [37, 80, 68, 70]);

        await service.Reply(new("m1", "Attached.", Attachments: [new(AttachmentId: "resume")]), default);
        Assert.Contains("JVBERg==", Encoding.UTF8.GetString(requests[^1].Body));

        // The files of the original come first, then the added ones.
        await service.Forward(
            new("m1", ["next@example.test"], Attachments: [new(AttachmentId: "resume")]),
            default
        );
        Assert.Equal(
            "plan.csv (text/csv, 20 bytes); resume.pdf (application/pdf, 4 bytes)",
            log.Records[^1].Changes.Single(change => change.Field == "Attachments").After
        );
    }

    [Fact]
    public async Task ADraftKeepsTheFilesThatAnEditNames()
    {
        routes["GET /drafts/r-7"] = () =>
            GmailFake.Reply(new { id = "r-7", message = Full("m1", subject: "Plan") });
        routes["PUT /upload/drafts/r-7"] = () => GmailFake.Reply(new { id = "r-7" });
        routes["POST /upload/drafts"] = () => GmailFake.Reply(new { id = "r-7" });
        files.Files["resume"] = ("resume.pdf", "application/pdf", [37, 80, 68, 70]);

        await service.CreateDraft(new("Text.", "Plan", Attachments: [new(AttachmentId: "resume")]), default);
        Assert.Contains("JVBERg==", Encoding.UTF8.GetString(requests[^1].Body));

        await service.UpdateDraft(
            "r-7",
            new("Edited.", Attachments: [new(MessageId: "m1", PartId: "1"), new(AttachmentId: "resume")]),
            default
        );
        Assert.Equal(
            (
                "plan.csv (text/csv, 20 bytes)",
                "plan.csv (text/csv, 20 bytes); resume.pdf (application/pdf, 4 bytes)"
            ),
            Pair(log.Records[^1].Changes, "Attachments")
        );
    }

    [Fact]
    public async Task ASavedFileThatCannotBeSentSendsNothing()
    {
        files.Files["program"] = ("setup.exe", "application/octet-stream", [77, 90]);
        files.Files["large"] = ("large.bin", "", new byte[10 * 1024 * 1024]);
        files.Files["question"] = ("answer.txt", "text/plain", [65]);
        Task<string> Send(string? missingScope, params MailAttachmentDto[] attachments) =>
            service.SendMessage(
                new(["next@example.test"], "Files", "Text.", Attachments: attachments),
                default,
                missingScope
            );

        await Rejected("attachment_missing", () => Send(null, new MailAttachmentDto(AttachmentId: "gone")));
        await Rejected("mail_missing", () => Send(null, new MailAttachmentDto(MessageId: "m1", PartId: "9")));
        await Rejected("blocked_mail_attachment", () =>
            Send(null, new MailAttachmentDto(AttachmentId: "program"))
        );
        await Rejected("mail_attachments_too_large", () =>
            Send(null, new(AttachmentId: "large"), new("one.txt", Text: "1"))
        );
        await Rejected("mail_attachments_too_large", () =>
            Send(null, new(AttachmentId: "large"), new(MessageId: "m1", PartId: "1"))
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            Send("knowledge:read", new MailAttachmentDto(AttachmentId: "question"))
        );
        Assert.Empty(requests);
        Assert.Empty(log.Records);
    }

    [Fact]
    public async Task TheLimitsOfTheAdminApplyToEveryMessageAtOnce()
    {
        routes["POST /upload/messages/send"] = () =>
            GmailFake.Reply(new { id = "sent8", threadId = "thread8" });
        routes["POST /upload/drafts"] = () => GmailFake.Reply(new { id = "r-9" });
        MailAttachmentDto[] Texts(int count) =>
            Enumerable.Range(1, count).Select(i => new MailAttachmentDto($"f{i}.txt", Text: "a")).ToArray();
        Task<string> Send(MailAttachmentDto[] attachments) =>
            service.SendMessage(
                new(["next@example.test"], "Files", "Text.", Attachments: attachments),
                default
            );

        await Send(Texts(10));
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => Send(Texts(11)));
        Assert.Equal("Use at most 10 files and 10 MiB in total.", error.Details!["reason"]);

        admin[Variables.MailFiles] = "11";
        await Send(Texts(11));

        // The files of the original count too.
        admin[Variables.MailFiles] = "1";
        await service.Forward(new("m1", ["next@example.test"]), default);
        await Rejected("mail_attachments_too_large", () =>
            service.Forward(new("m1", ["next@example.test"], Attachments: Texts(1)), default)
        );
        await Rejected("mail_attachments_too_large", () =>
            service.Reply(new("m1", "Text.", Attachments: Texts(2)), default)
        );
        await Rejected("mail_attachments_too_large", () =>
            service.CreateDraft(new("Text.", "Plan", Attachments: Texts(2)), default)
        );

        admin[Variables.MailFiles] = "10";
        files.Files["large"] = ("large.bin", "", new byte[10 * 1024 * 1024]);
        MailAttachmentDto[] large = [new(AttachmentId: "large"), new("one.txt", Text: "1")];
        await Rejected("mail_attachments_too_large", () => Send(large));
        admin[Variables.MailFilesMib] = "11";
        await Send(large);
        admin[Variables.MailFilesMib] = "1";
        await Rejected("mail_attachments_too_large", () => Send([new(AttachmentId: "large")]));
    }

    [Fact]
    public async Task ManagingMailNeedsTheSeparateGmailPermission()
    {
        credentials.Modify = false;
        await Rejected("mail_modify_denied", () =>
            service.CreateDraft(new("Draft text.", "Plan", ["a@example.test"]), default)
        );
        await Rejected("mail_modify_denied", () => service.Modify(new(["m1"], Read: true), default));
        await Rejected("mail_modify_denied", () => service.Trash(new(true, MessageId: "m1"), default));
        await Rejected("mail_modify_denied", () => service.CreateLabel(new("Projects"), default));
        await Rejected("mail_modify_denied", () => service.DeleteLabel("Label_8", default));
        Assert.Empty(gmail.Calls);
        Assert.Empty(log.Records);

        // Reading and replying use the read and send permissions only.
        Assert.Equal("Quarterly plan", (await service.GetMessage("m1", default)).Subject);
        credentials.Email = null;
        await Rejected("mail_disconnected", () => service.GetMessage("m1", default));
    }

    [Fact]
    public async Task ADraftIsSavedEditedSentOrDeletedWithItsHistory()
    {
        routes["POST /upload/drafts"] = () => GmailFake.Reply(new { id = "r-7" });
        var id = await service.CreateDraft(new("Draft text.", "Plan", ["first@example.test"]), default);
        Assert.Equal("r-7", id);
        var created = Assert.Single(requests);
        Assert.Contains("uploadType=multipart", created.Url);
        Assert.Contains("Subject: Plan\r\n", Encoding.UTF8.GetString(created.Body));
        Assert.DoesNotContain("threadId", Encoding.UTF8.GetString(created.Body));
        var (action, target, changes) = log.Records[^1];
        Assert.Equal(("mail_draft_create", "mail draft=r-7"), (action, target));
        Assert.Equal("Draft text.", changes.Single(change => change.Field == "Body").After);

        routes["GET /drafts/r-7"] = () =>
            GmailFake.Reply(
                new
                {
                    id = "r-7",
                    message = Full("d1", subject: "Plan", body: "Draft text.", attachment: false),
                }
            );
        routes["PUT /upload/drafts/r-7"] = () => GmailFake.Reply(new { id = "r-7" });
        Assert.True(
            await service.UpdateDraft("r-7", new("Edited text.", To: ["first@example.test"]), default)
        );
        (action, target, changes) = log.Records[^1];
        Assert.Equal(("mail_draft_update", "mail draft=r-7"), (action, target));
        var body = changes.Single(change => change.Field == "Body");
        Assert.Equal(("Draft text.", "Edited text."), (body.Before, body.After));
        Assert.Contains("Subject: Plan\r\n", Encoding.UTF8.GetString(requests[^1].Body));

        routes["POST /drafts/send"] = () => GmailFake.Reply(new { id = "sent3", threadId = "threadd1" });
        Assert.Equal("sent3", await service.SendDraft(new("r-7", "list-1", "task-1"), default));
        Assert.Equal("{\"id\":\"r-7\"}", Encoding.UTF8.GetString(requests[^1].Body));
        (action, target, _) = log.Records[^1];
        Assert.Equal(("mail_draft_send", "list=list-1 task=task-1"), (action, target));

        routes["DELETE /drafts/r-7"] = () => new HttpResponseMessage(HttpStatusCode.NoContent);
        Assert.True(await service.DeleteDraft(new("r-7"), default));
        (action, _, changes) = log.Records[^1];
        Assert.Equal("mail_draft_delete", action);
        Assert.Equal(("Draft text.", null), Pair(changes, "Body"));

        await Rejected("invalid_mail", () => service.UpdateDraft("../r-7", new("Text."), default));
        await Rejected("invalid_mail", () =>
            service.CreateDraft(new("Text.", "Subject", ReplyToMessageId: "m1"), default)
        );
    }

    [Fact]
    public async Task AReplyDraftJoinsTheConversation()
    {
        routes["POST /upload/drafts"] = () => GmailFake.Reply(new { id = "r-8" });
        await service.CreateDraft(new("I will reply soon.", ReplyToMessageId: "m1"), default);
        var raw = Encoding.UTF8.GetString(Assert.Single(requests).Body);
        Assert.Contains("\"threadId\":\"threadm1\"", raw);
        Assert.Contains("To: sender@example.test\r\n", raw);
        Assert.Contains("Subject: Re: Quarterly plan\r\n", raw);
        Assert.Contains("In-Reply-To: <original-1@example.test>\r\n", raw);
    }

    [Fact]
    public async Task ReadStarArchiveAndLabelsChangeInOneCall()
    {
        routes["GET /labels"] = () =>
            GmailFake.Reply(
                new
                {
                    labels = new[]
                    {
                        new
                        {
                            id = "Label_8",
                            name = "Projects",
                            type = "user",
                        },
                    },
                }
            );
        routes["POST /messages/m1/modify"] = () => GmailFake.Reply(new { id = "m1" });

        Assert.True(
            await service.Modify(
                new(["m1"], Read: true, Starred: true, Archived: true, AddLabelIds: ["Label_8"]),
                default
            )
        );

        var change = JsonElement.Parse(requests[^1].Body);
        Assert.Equal(["Label_8", "STARRED"], Labels(change, "addLabelIds"));
        Assert.Equal(["INBOX", "UNREAD"], Labels(change, "removeLabelIds"));
        var (action, target, changes) = Assert.Single(log.Records);
        Assert.Equal(("mail_modify", "mail message=m1"), (action, target));
        var fields = changes.ToDictionary(field => field.Field, field => field.After);
        Assert.Equal(
            ("Quarterly plan", "Yes", "Yes", "Yes"),
            (fields["Subject"], fields["Read"], fields["Starred"], fields["Archived"])
        );
        Assert.Equal("Projects", fields["Added labels"]);
        Assert.Null(fields["Important"]);

        routes["POST /messages/batchModify"] = () => new HttpResponseMessage(HttpStatusCode.NoContent);
        await service.Modify(new(["m1", "m2"], Read: false), default);
        change = JsonElement.Parse(requests[^1].Body);
        Assert.Equal(["m1", "m2"], Labels(change, "ids"));
        Assert.Equal(["UNREAD"], Labels(change, "addLabelIds"));
        Assert.Equal("mail", log.Records[^1].Target);

        routes["GET /threads/threadm1"] = () =>
            GmailFake.Reply(new { id = "threadm1", messages = new[] { Full("m1") } });
        routes["POST /threads/threadm1/modify"] = () => GmailFake.Reply(new { id = "threadm1" });
        await service.Modify(new(ThreadId: "threadm1", Archived: false, Important: true), default);
        Assert.Equal("mail thread=threadm1", log.Records[^1].Target);

        var calls = gmail.Calls.Count;
        await Rejected("invalid_mail", () => service.Modify(new(["m1"]), default));
        await Rejected("invalid_mail", () =>
            service.Modify(new(["m1"], ThreadId: "threadm1", Read: true), default)
        );
        await Rejected("invalid_mail", () => service.Modify(new(["m1"], AddLabelIds: ["TRASH"]), default));
        await Rejected("invalid_mail", () =>
            service.Modify(new(["m1"], Starred: true, RemoveLabelIds: ["STARRED"]), default)
        );
        Assert.Equal(calls, gmail.Calls.Count);
    }

    [Fact]
    public async Task TrashMovesAMessageOrConversationAndRestoresIt()
    {
        routes["POST /messages/m1/trash"] = () => GmailFake.Reply(new { id = "m1" });
        Assert.True(await service.Trash(new(true, MessageId: "m1"), default));
        Assert.Equal(
            ("POST", "/gmail/v1/users/me/messages/m1/trash?fields=id"),
            (requests[^1].Method, requests[^1].Url)
        );
        var (_, target, changes) = log.Records[^1];
        Assert.Equal("mail message=m1", target);
        Assert.Equal("Moved to Trash", changes.Single(change => change.Field == "Trash").After);

        routes["GET /threads/threadm1"] = () =>
            GmailFake.Reply(new { id = "threadm1", messages = new[] { Full("m1") } });
        routes["POST /threads/threadm1/untrash"] = () => GmailFake.Reply(new { id = "threadm1" });
        Assert.True(
            await service.Trash(new(false, ThreadId: "threadm1", ListId: "list-1", TaskId: "task-1"), default)
        );
        (_, target, changes) = log.Records[^1];
        Assert.Equal("list=list-1 task=task-1", target);
        Assert.Equal("Restored from Trash", changes.Single(change => change.Field == "Trash").After);
        Assert.DoesNotContain(gmail.Calls, call => call.StartsWith("DELETE", StringComparison.Ordinal));

        await Rejected("invalid_mail", () => service.Trash(new(true), default));
        await Rejected("invalid_mail", () => service.Trash(new(true, "m1", "threadm1"), default));
    }

    [Fact]
    public async Task OwnLabelsCanBeCreatedRenamedAndDeletedButSystemLabelsCannot()
    {
        routes["GET /labels"] = () =>
            GmailFake.Reply(
                new
                {
                    labels = new object[]
                    {
                        new
                        {
                            id = "Label_8",
                            name = "Projects",
                            type = "user",
                        },
                        new
                        {
                            id = "INBOX",
                            name = "INBOX",
                            type = "system",
                        },
                        new
                        {
                            id = "Label_2",
                            name = "Archive",
                            type = "user",
                        },
                    },
                }
            );
        var labels = await service.Labels(default);
        Assert.Equal(["INBOX", "Label_2", "Label_8"], labels.Select(label => label.Id));

        routes["POST /labels"] = () =>
            GmailFake.Reply(
                new
                {
                    id = "Label_9",
                    name = "Projects/2027",
                    type = "user",
                    color = new { textColor = "#ffffff", backgroundColor = "#16a766" },
                }
            );
        Assert.Equal(
            "Label_9",
            await service.CreateLabel(
                new("Projects/2027", BackgroundColor: "#16a766", TextColor: "#ffffff"),
                default
            )
        );
        var body = JsonElement.Parse(requests[^1].Body);
        Assert.Equal("Projects/2027", body.GetProperty("name").GetString());
        Assert.Equal("#16a766", body.GetProperty("color").GetProperty("backgroundColor").GetString());
        Assert.False(body.TryGetProperty("labelListVisibility", out _));
        var (action, target, changes) = log.Records[^1];
        Assert.Equal(("mail_label_create", "mail label=Label_9"), (action, target));
        Assert.Equal("#ffffff on #16a766", changes.Single(change => change.Field == "Colour").After);

        routes["POST /labels"] = () => new HttpResponseMessage(HttpStatusCode.Conflict);
        await Rejected("mail_label_exists", () => service.CreateLabel(new("Projects/2027"), default));

        routes["GET /labels/Label_9"] = () =>
            GmailFake.Reply(
                new
                {
                    id = "Label_9",
                    name = "Projects/2027",
                    type = "user",
                }
            );
        routes["PATCH /labels/Label_9"] = () =>
            GmailFake.Reply(
                new
                {
                    id = "Label_9",
                    name = "Projects 2027",
                    type = "user",
                }
            );
        Assert.True(await service.UpdateLabel("Label_9", new("Projects 2027"), default));
        (action, _, changes) = log.Records[^1];
        Assert.Equal("mail_label_update", action);
        Assert.Equal(("Projects/2027", "Projects 2027"), Pair(changes, "Name"));

        routes["GET /labels/Label_9"] = () =>
            GmailFake.Reply(
                new
                {
                    id = "Label_9",
                    name = "Projects 2027",
                    type = "user",
                }
            );
        routes["DELETE /labels/Label_9"] = () => new HttpResponseMessage(HttpStatusCode.NoContent);
        Assert.True(await service.DeleteLabel("Label_9", default));
        (action, _, changes) = log.Records[^1];
        Assert.Equal("mail_label_delete", action);
        Assert.Equal(("Projects 2027", null), Pair(changes, "Name"));

        var calls = gmail.Calls.Count;
        await Rejected("invalid_mail_label", () => service.DeleteLabel("INBOX", default));
        await Rejected("invalid_mail_label", () => service.UpdateLabel("STARRED", new("Starred"), default));
        await Rejected("invalid_mail_label", () => service.CreateLabel(new(" Projects"), default));
        await Rejected("invalid_mail_label", () =>
            service.CreateLabel(new("Projects", BackgroundColor: "#16a766"), default)
        );
        Assert.Equal(calls, gmail.Calls.Count);
    }

    private static async Task Rejected<T>(string code, Func<Task<T>> action)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(action);
        Assert.Equal(code, error.Message);
    }

    private static (string? Before, string? After) Pair(FieldChange[] changes, string field)
    {
        var change = changes.Single(change => change.Field == field);
        return (change.Before, change.After);
    }

    private static string[] Labels(JsonElement body, string name) =>
        body.GetProperty(name)
            .EnumerateArray()
            .Select(item => item.GetString()!)
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string Url(string text) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(text));

    // The first text part of an uploaded message, decoded.
    private static string Text(string raw)
    {
        var start = raw.IndexOf("Content-Type: text/plain", StringComparison.Ordinal);
        var body = raw.IndexOf("\r\n\r\n", start, StringComparison.Ordinal) + 4;
        var end = raw.IndexOf("\r\n--", body, StringComparison.Ordinal);
        var encoded = raw[body..(end < 0 ? raw.Length : end)].Replace("\r\n", "");
        // MIME text uses CRLF line breaks.
        return Encoding.UTF8.GetString(Convert.FromBase64String(encoded)).ReplaceLineEndings("\n");
    }

    private static object Full(
        string id,
        string subject = "Quarterly plan",
        string body = Original,
        bool attachment = true
    )
    {
        var headers = new[]
        {
            new { name = "From", value = "Sender <sender@example.test>" },
            new { name = "To", value = "user@example.test, colleague@example.test" },
            new { name = "Cc", value = "cc@example.test" },
            new { name = "Subject", value = subject },
            new { name = "Date", value = "Tue, 14 Dec 2026 09:00:00 -0800" },
            new { name = "Message-ID", value = "<original-1@example.test>" },
            new { name = "References", value = "<earlier@example.test>" },
        };
        var text = new
        {
            partId = "0",
            mimeType = "text/plain",
            filename = "",
            headers = Array.Empty<object>(),
            body = new { data = Url(body), size = body.Length },
        };
        var file = new
        {
            partId = "1",
            mimeType = "text/csv",
            filename = "plan.csv",
            headers = Array.Empty<object>(),
            body = new { attachmentId = "att-1", size = Csv.Length },
        };
        return new
        {
            id,
            threadId = "thread" + id,
            labelIds = new[] { "INBOX", "UNREAD" },
            snippet = "Could we review the quarterly plan?",
            internalDate = "1797613200000",
            payload = new
            {
                partId = "",
                mimeType = "multipart/mixed",
                filename = "",
                headers,
                body = new { size = 0 },
                parts = attachment ? new object[] { text, file } : [text],
            },
        };
    }
}
