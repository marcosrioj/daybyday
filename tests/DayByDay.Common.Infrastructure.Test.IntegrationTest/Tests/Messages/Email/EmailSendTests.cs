using System.Net;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Email;

// What the user or an assistant sends from a mailbox: to whom, with which files, and once.
[Collection("planning")]
public sealed class EmailSendTests(PlanningDatabase database)
{
    private const string Lee = "Lee Sample <lee@example.test>";
    private const string Csv = "name,total\nSample,2\n";
    private const string Upload = "POST /upload/messages/send";
    private const string Todo = ConversationEntry.Task;
    private const string Event = ConversationEntry.Event;

    private static readonly EmailSendRequestDto Short = new(["lee@example.test"], "Lunch", "On Friday?");

    private static Task<MessageHarness> Start(PlanningDatabase database) =>
        MessageHarness.Start(database, SmsModes.Disabled);

    // An email with a file, a name for answers and somebody else among its recipients.
    private static FakeMail Plan(FakeMailbox mailbox) =>
        mailbox.Receives(
            Lee,
            "Quarterly plan",
            "Could we review the quarterly plan?\nThe file is attached.",
            to: "ana@example.test, colleague@example.test",
            cc: "cc@example.test",
            files: [FakeFile.Of("plan.csv", Csv, "text/csv")],
            headers: [("Message-ID", "<original-1@example.test>"), ("References", "<earlier@example.test>")]
        );

    // The newest entry of the log with its changes by name.
    private static async Task<(string Action, string Target, Dictionary<string, string?> After)> Last(
        MessageHarness app,
        MessageOwner owner
    )
    {
        var entry = (await app.Activity(owner.Id)).Items[0];
        var changes = await app.Changes(owner.Id, entry.Id);
        return (entry.Action, entry.Target, changes.ToDictionary(item => item.Field, item => item.After));
    }

    private static async Task<ApiErrorException> Fails(Func<Task> act, string code, int status = 422)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(act);
        Assert.Equal((code, status), (error.Message, error.Status));
        return error;
    }

    // How many sealed files of the user wait in the object store.
    private static async Task<int> Stored(MessageHarness app, MessageOwner owner) =>
        (await app.Store.List($"messages/{owner.Id:N}/", default)).Length;

    // ---- one email ----

    [PlanningFact]
    public async Task AnEmailGoesOutOnceWithItsFilesAndTheLogOnlyNamesThem()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        app.Gmail.Forget();
        byte[] pdf = [37, 80, 68, 70, 45, 49, 46, 55];
        var sent = await ana.SendEmail(
            new(
                ["first@example.test", "second@example.test"],
                "Résumé and report",
                "See the attached files.",
                Cc: ["third@example.test"],
                Bcc: ["hidden@example.test"],
                Attachments:
                [
                    new("report.csv", Text: Csv),
                    new("Résumé.pdf", Base64: Convert.ToBase64String(pdf)),
                ]
            )
        );
        Assert.Equal((MessageStates.Accepted, null, null), (sent.State, sent.Reason, sent.Message));
        Assert.Equal([Upload], app.Gmail.Calls);
        var mail = Assert.Single(mailbox.Sent);
        Assert.Equal(
            ("ana@example.test", "Résumé and report", "See the attached files."),
            (mail.From, mail.Subject, mail.Text)
        );
        Assert.Equal(["first@example.test", "second@example.test"], mail.To);
        Assert.Equal(["third@example.test"], mail.Cc);
        Assert.Equal(["hidden@example.test"], mail.Bcc);
        Assert.Equal(
            [("report.csv", "text/csv"), ("Résumé.pdf", "application/pdf")],
            mail.Files.Select(file => (file.Name, file.Type))
        );
        Assert.Equal(Csv, Encoding.UTF8.GetString(mail.Files[0].Content));
        Assert.Equal(pdf, mail.Files[1].Content);

        // The mailbox has the files now, so nothing of them stays in the object store.
        Assert.Equal(0, await Stored(app, ana));
        var (action, target, after) = await Last(app, ana);
        Assert.Equal(("messages_send", $"messages message={sent.MessageId:D}"), (action, target));
        Assert.Equal(
            "report.csv (text/csv, 20 bytes); Résumé.pdf (application/pdf, 8 bytes)",
            after["Attachments"]
        );
        Assert.Equal(
            ("ana@example.test", "hidden@example.test", "See the attached files."),
            (after["From"], after["Bcc"], after["Body"])
        );
        Assert.DoesNotContain(after.Values, value => value?.Contains("name,total") == true);

        // The next look finds the copy of the mailbox, which is the same message.
        await app.Look();
        var thread = await ana.Thread(sent.ThreadId!.Value);
        var message = Assert.Single(thread.Messages);
        Assert.Equal(
            (sent.MessageId, MessageStates.Sent, MessageEntry.Out, MessageEntry.Participant),
            (message.Id, message.State, message.Direction, message.Leg)
        );
        Assert.Equal((mail.Id, mail.ThreadId), (message.Email!.RemoteId, message.Email.RemoteThreadId));
        Assert.Equal(["hidden@example.test"], message.Email.Bcc);
        Assert.Equal(["report.csv", "Résumé.pdf"], message.Email.Files.Select(file => file.FileName));
        Assert.Equal(0, thread.Thread.Unread);
        Assert.Single(mailbox.Sent);
        Assert.Equal(1, app.Gmail.Count(Upload));

        // Its file is read from the mailbox.
        var file = await ana.Do(service => service.File(message.Id, message.Email.Files[0].Id, default));
        Assert.Equal(("report.csv", Csv), (file.FileName, file.Text));
    }

    [PlanningFact]
    public async Task WhatBreaksARuleIsNeitherSentNorSaved()
    {
        await using var app = await Start(database);
        var ana = app.User();
        await Fails(() => ana.SendEmail(Short), "email_disconnected");
        await ana.Mailbox();
        app.Gmail.Forget();
        EmailSendRequestDto[] rows =
        [
            Short with
            {
                To = [],
            },
            Short with
            {
                To = ["Lee <lee@example.test>"],
            },
            Short with
            {
                To = ["lee@example.test\r\nBcc: other@example.test"],
            },
            Short with
            {
                Cc = ["LEE@example.test"],
            },
            Short with
            {
                Subject = "",
            },
            Short with
            {
                Subject = "Two\nlines",
            },
            Short with
            {
                Body = new('a', 16_001),
            },
            Short with
            {
                ItemKind = Todo,
            },
        ];
        foreach (var row in rows)
        {
            var error = await Fails(() => ana.SendEmail(row), "invalid_message");
            Assert.NotNull(error.Details!["field"]);
        }
        EmailAttachmentDto[] files =
        [
            new("a.txt"),
            new("a.txt", Text: "a", Base64: "YQ=="),
            new("../a.txt", Text: "a"),
            new("a.txt", Base64: "***"),
        ];
        foreach (var file in files)
        {
            await Fails(() => ana.SendEmail(Short with { Attachments = [file] }), "invalid_email_attachment");
        }
        await Fails(
            () => ana.SendEmail(Short with { Attachments = [new("setup.exe", Base64: "TVo=")] }),
            "blocked_email_attachment"
        );
        await Fails(
            () => ana.SendEmail(Short with { AccountId = Guid.NewGuid() }),
            "message_account_missing",
            404
        );
        Assert.Empty(app.Gmail.Calls);
        Assert.Empty((await ana.Threads()).Items);
        Assert.DoesNotContain("messages_send", await ana.Actions());
        Assert.Equal(0, await Stored(app, ana));
    }

    // ---- answers ----

    [PlanningFact]
    public async Task AReplyToAllJoinsTheConversationAndQuotesTheOriginal()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var plan = Plan(mailbox);
        await app.Look();
        var task = await ana.Todo("Prepare the review", due: null);
        var thread = (await ana.Thread(plan)).Thread.Id;
        await ana.Link(thread, Todo, task);

        var original = (await ana.Message(plan))!.Id;
        var preview = (
            await ana.Do(service =>
                service.Reply(
                    new(original),
                    new("Thursday works.", new(ReplyAll: true), Preview: true),
                    default
                )
            )
        )
            .Message!
            .Email!;
        Assert.Equal(["lee@example.test", "colleague@example.test"], preview.To);
        Assert.Equal(["cc@example.test"], preview.Cc);
        Assert.Equal((true, "Thursday works."), (preview.Quotes, preview.Text));
        Assert.Empty(mailbox.Sent);

        var sent = await ana.Do(service =>
            service.Reply(
                new(ThreadId: thread),
                new("Thursday works.", new(ReplyAll: true, Cc: ["cc@example.test", "added@example.test"])),
                default
            )
        );
        var mail = Assert.Single(mailbox.Sent);
        Assert.Equal(
            (thread, plan.ThreadId, "Re: Quarterly plan"),
            (sent.ThreadId, mail.ThreadId, mail.Subject)
        );
        Assert.Equal(["lee@example.test", "colleague@example.test"], mail.To);
        Assert.Equal(["cc@example.test", "added@example.test"], mail.Cc);
        Assert.Equal(
            ("<original-1@example.test>", "<earlier@example.test> <original-1@example.test>"),
            (mail.Header("In-Reply-To"), mail.Header("References"))
        );
        Assert.StartsWith("Thursday works.\n\nOn ", mail.Text, StringComparison.Ordinal);
        Assert.Contains("> Could we review the quarterly plan?\n", mail.Text);
        // The log and the conversation keep the user's own words.
        var (action, target, after) = await Last(app, ana);
        Assert.Equal(
            ("messages_reply", $"list=@default task={task}"),
            (action, target.Replace((await ana.Todo(task)).ListId, "@default"))
        );
        Assert.Equal("Thursday works.", after["Body"]);
        Assert.Equal("The original message is below the text.", after["Quoted text"]);
        Assert.DoesNotContain(after.Values, value => value?.Contains("quarterly plan?") == true);
        await app.Look();
        var last = (await ana.Thread(thread)).Messages[^1];
        Assert.Equal(("Thursday works.", MessageStates.Sent), (last.Text, last.State));
        Assert.Contains("> Could we review the quarterly plan?", last.Email!.Quoted);
        Assert.Equal(original, last.ParentId);
    }

    // The address for answers counts, and never the user's own one.
    [PlanningFact]
    public async Task AnAnswerGoesWhereTheOriginalAsksFor()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var asks = mailbox.Receives(
            Lee,
            "Interview",
            "Are you free?",
            headers: ("Reply-To", "\"Jobs, Example\" <jobs@example.test>")
        );
        var bare = mailbox.Receives(Lee, "", "No subject and no ID.", headers: ("Message-ID", ""));
        await app.Look();
        await ana.Do(service =>
            service.Reply(new(RemoteId: asks.Id), new("Yes.", new(Quote: false)), default)
        );
        var mail = mailbox.Sent[^1];
        Assert.Equal(["jobs@example.test"], mail.To);
        Assert.Equal(("Re: Interview", "Yes."), (mail.Subject, mail.Text));
        Assert.Empty(mail.Cc);

        await ana.Do(service => service.Reply(new(RemoteId: bare.Id), new("Hello."), default));
        mail = mailbox.Sent[^1];
        Assert.Equal(["lee@example.test"], mail.To);
        Assert.Equal((null, bare.ThreadId), (mail.Header("In-Reply-To"), mail.ThreadId));

        // An answer to the user's own email goes to the people who got it.
        var own = mailbox.Sent[0];
        await ana.Do(service =>
            service.Reply(new(RemoteId: own.Id), new("One more thing.", new(ReplyAll: true)), default)
        );
        Assert.Equal(["jobs@example.test"], mailbox.Sent[^1].To);
    }

    // The mailbox no longer has the original. The copy here says enough for an answer, and its files are gone.
    [PlanningFact]
    public async Task AnOriginalThatWasDeletedThereCanStillBeAnswered()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var plan = Plan(mailbox);
        await app.Look();
        var message = (await ana.Message(plan))!;
        mailbox.Delete(plan);
        await app.Look();
        Assert.True((await ana.Message(plan))!.Email!.Missing);

        await ana.Do(service => service.Reply(new(message.Id), new("Thursday works."), default));
        var mail = mailbox.Sent[^1];
        Assert.Equal(["lee@example.test"], mail.To);
        Assert.Equal("Re: Quarterly plan", mail.Subject);
        Assert.Equal("<earlier@example.test> <original-1@example.test>", mail.Header("References"));
        Assert.Contains("> Could we review the quarterly plan?", mail.Text);

        var error = await Fails(
            () => ana.Do(service => service.Forward(new(message.Id), new(["next@example.test"]), default)),
            "invalid_message"
        );
        Assert.Equal("includeAttachments", error.Details!["field"]);
        await Fails(
            () => ana.Do(service => service.File(message.Id, message.Email!.Files[0].Id, default)),
            "email_file_missing",
            404
        );
        await ana.Do(service =>
            service.Forward(new(message.Id), new(["next@example.test"], IncludeAttachments: false), default)
        );
        Assert.Contains("Could we review the quarterly plan?", mailbox.Sent[^1].Text);
    }

    [PlanningFact]
    public async Task AForwardStartsAConversationWithTheFilesOfTheOriginal()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var plan = Plan(mailbox);
        await app.Look();
        var task = await ana.Todo("Prepare the review", due: null);
        var resume = await ana.File("task", task, "resume.pdf", "%PDF", "application/pdf");

        var original = (await ana.Message(plan))!.Id;
        var sent = await ana.Do(service =>
            service.Forward(
                new(original),
                new(["next@example.test"], "For your review.", Attachments: [new(AttachmentId: resume)]),
                default
            )
        );
        var mail = Assert.Single(mailbox.Sent);
        Assert.Equal(("Fwd: Quarterly plan", null), (mail.Subject, mail.Header("In-Reply-To")));
        Assert.NotEqual(plan.ThreadId, mail.ThreadId);
        Assert.Contains(
            "For your review.\n\n---------- Forwarded message ---------\nFrom: Lee Sample <lee@example.test>\n",
            mail.Text
        );
        // The files of the original come first, then the added ones.
        Assert.Equal(["plan.csv", "resume.pdf"], mail.Files.Select(file => file.Name));
        Assert.Equal(Csv, Encoding.UTF8.GetString(mail.Files[0].Content));
        var (action, _, after) = await Last(app, ana);
        Assert.Equal(
            ("messages_forward", "plan.csv (text/csv, 20 bytes); resume.pdf (application/pdf, 4 bytes)"),
            (action, after["Attachments"])
        );
        Assert.NotEqual((await ana.Thread(plan)).Thread.Id, sent.ThreadId);
        Assert.Equal("For your review.", (await ana.Thread(sent.ThreadId!.Value)).Messages[0].Text);
    }

    // ---- files ----

    // New files, saved ones and those of another email stand together as the request names them.
    [PlanningFact]
    public async Task FilesOfEverySourceAreSentInTheOrderAsked()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var plan = Plan(mailbox);
        await app.Look();
        var saved = (await ana.Message(plan))!.Email!.Files[0].Id;
        var task = await ana.Todo("Apply", due: null);
        var resume = await ana.File("task", task, "Résumé.pdf", "%PDF", "application/octet-stream");
        var question = await ana.Question("Where are my notes?", "Attached.");
        var notes = await ana.File(
            "question",
            question.ToString("D"),
            "notes.md",
            "Olá",
            "text/markdown; charset=utf-8"
        );
        await ana.SendEmail(
            Short with
            {
                Attachments =
                [
                    new(AttachmentId: resume),
                    new("new.txt", Text: "New."),
                    new("renamed.csv", RemoteId: plan.Id, PartId: "1"),
                    new(FileId: saved),
                    new(AttachmentId: notes),
                ],
            }
        );
        var files = Assert.Single(mailbox.Sent).Files;
        Assert.Equal(
            [
                ("Résumé.pdf", "application/pdf", "%PDF"),
                ("new.txt", "text/plain", "New."),
                ("renamed.csv", "text/csv", Csv),
                ("plan.csv", "text/csv", Csv),
                ("notes.md", "text/markdown", "Olá"),
            ],
            files.Select(file => (file.Name, file.Type, Encoding.UTF8.GetString(file.Content)))
        );
        Assert.Equal(
            "Résumé.pdf (application/pdf, 4 bytes); new.txt (text/plain, 4 bytes); renamed.csv (text/csv, 20 bytes); "
                + "plan.csv (text/csv, 20 bytes); notes.md (text/markdown, 4 bytes)",
            (await Last(app, ana)).After["Attachments"]
        );
    }

    [PlanningFact]
    public async Task AFileThatCannotBeSentSendsNothing()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var plan = Plan(mailbox);
        await app.Look();
        var task = await ana.Todo("Apply", due: null);
        var program = await ana.File("task", task, "setup.exe", "MZ");
        var large = await ana.File("task", task, "large.bin", new byte[10 * 1024 * 1024]);
        var question = await ana.Question("Where is it?", "Attached.");
        var answer = await ana.File("question", question.ToString("D"), "answer.txt", "A");
        var bob = app.User();
        var foreign = await bob.File("task", await bob.Todo("Theirs", due: null), "theirs.txt", "B");

        Task<MessageSendResultDto> Send(params EmailAttachmentDto[] files) =>
            ana.SendEmail(Short with { Attachments = files });
        await Fails(() => Send(new EmailAttachmentDto(AttachmentId: "gone")), "attachment_missing", 404);
        await Fails(() => Send(new EmailAttachmentDto(AttachmentId: foreign)), "attachment_missing", 404);
        await Fails(
            () => Send(new EmailAttachmentDto(RemoteId: plan.Id, PartId: "9")),
            "email_file_missing",
            404
        );
        await Fails(() => Send(new EmailAttachmentDto(FileId: Guid.NewGuid())), "email_file_missing", 404);
        await Fails(() => Send(new EmailAttachmentDto(RemoteId: "gone", PartId: "1")), "email_missing", 404);
        await Fails(() => Send(new EmailAttachmentDto(AttachmentId: program)), "blocked_email_attachment");
        await Fails(
            () => Send(new EmailAttachmentDto("setup.exe", RemoteId: plan.Id, PartId: "1")),
            "blocked_email_attachment"
        );
        await Fails(
            () => Send(new(AttachmentId: large), new("one.txt", Text: "1")),
            "email_attachments_too_large",
            413
        );
        await Fails(
            () => Send(new(AttachmentId: large), new(RemoteId: plan.Id, PartId: "1")),
            "email_attachments_too_large",
            413
        );

        // An assistant that may only send gets at no file of the planner or the memory this way.
        Task<MessageSendResultDto> Agent(string file, params string[] scopes) =>
            ana.Do(
                service =>
                    service.SendMessage(new(Short with { Attachments = [new(AttachmentId: file)] }), default),
                "Claude",
                [McpScopes.EmailSend, .. scopes]
            );
        var error = await Fails(() => Agent(large), "insufficient_scope", 403);
        Assert.Equal(McpScopes.PlanningRead, error.Details!["requiredScope"]);
        error = await Fails(() => Agent(answer, McpScopes.PlanningRead), "insufficient_scope", 403);
        Assert.Equal(McpScopes.MemoryRead, error.Details!["requiredScope"]);
        Assert.Equal(0, app.Gmail.Count(Upload));
        Assert.DoesNotContain("messages_send", await ana.Actions());
        await Agent(answer, McpScopes.PlanningRead, McpScopes.MemoryRead);
        Assert.Equal("answer.txt", Assert.Single(Assert.Single(mailbox.Sent).Files).Name);
    }

    [PlanningFact]
    public async Task TheLimitsOfTheAdminCountForEveryEmailAtOnce()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var plan = Plan(mailbox);
        EmailAttachmentDto[] Texts(int count) =>
            [.. Enumerable.Range(1, count).Select(i => new EmailAttachmentDto($"f{i}.txt", Text: "a"))];
        Task<MessageSendResultDto> Send(EmailAttachmentDto[] files) =>
            ana.SendEmail(Short with { Attachments = files });
        Task TooMany(Func<Task> act) => Fails(act, "email_attachments_too_large", 413);

        await Send(Texts(10));
        var error = await Fails(() => Send(Texts(11)), "email_attachments_too_large", 413);
        Assert.Equal("Use at most 10 files and 10 MiB in total.", error.Details!["reason"]);
        app.Settings[Variables.EmailFiles] = "11";
        Assert.Equal(11, (await ana.Messages()).Email.Files);
        await Send(Texts(11));

        // The files of the original count too.
        app.Settings[Variables.EmailFiles] = "1";
        await ana.Do(service => service.Forward(new(RemoteId: plan.Id), new(["next@example.test"]), default));
        await TooMany(() =>
            ana.Do(service =>
                service.Forward(
                    new(RemoteId: plan.Id),
                    new(["next@example.test"], Attachments: Texts(1)),
                    default
                )
            )
        );
        await TooMany(() =>
            ana.Do(service =>
                service.Reply(new(RemoteId: plan.Id), new("Text.", new(Attachments: Texts(2))), default)
            )
        );
        await TooMany(() =>
            ana.Do(service => service.CreateDraft(new(new("Text.", "Plan", Attachments: Texts(2))), default))
        );

        app.Settings[Variables.EmailFiles] = "10";
        var task = await ana.Todo("Apply", due: null);
        var large = await ana.File("task", task, "large.bin", new byte[10 * 1024 * 1024]);
        EmailAttachmentDto[] both = [new(AttachmentId: large), new("one.txt", Text: "1")];
        await TooMany(() => Send(both));
        app.Settings[Variables.EmailFilesMib] = "11";
        await Send(both);
        app.Settings[Variables.EmailFilesMib] = "1";
        await TooMany(() => Send([new(AttachmentId: large)]));
        Assert.Equal(4, mailbox.Sent.Length);
    }

    // ---- previews and approvals ----

    // A preview sends nothing. Its approval sends exactly that email, and only once.
    [PlanningFact]
    public async Task AnApprovalSendsWhatWasShownAndSendsItOnce()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        app.Gmail.Forget();
        var request = Short with { Bcc = ["hidden@example.test"], Attachments = [new("a.txt", Text: "one")] };
        var preview = await ana.PreviewEmail(request);
        Assert.Equal(
            ("ana@example.test", "Lunch", "On Friday?", false, null),
            (preview.From, preview.Subject, preview.Text, preview.Quotes, preview.Problem)
        );
        Assert.Equal(["lee@example.test"], preview.To);
        Assert.Equal(["hidden@example.test"], preview.Bcc);
        Assert.Equal(new EmailPreviewFileDto("a.txt", "text/plain", 3), Assert.Single(preview.Files));
        Assert.Equal(
            (MessageChannels.Email, "google", MessageOwner.Address),
            (preview.Account.Channel, preview.Account.Provider, preview.Account.Sender)
        );
        Assert.Empty(app.Gmail.Calls);
        Assert.Empty((await ana.Threads()).Items);

        EmailSendRequestDto[] others =
        [
            request with
            {
                Body = "On Saturday?",
            },
            request with
            {
                To = ["max@example.test"],
            },
            request with
            {
                Bcc = null,
            },
            request with
            {
                Subject = "Dinner",
            },
            request with
            {
                Attachments = [new("a.txt", Text: "two")],
            },
            request with
            {
                Attachments = [new("b.txt", Text: "one")],
            },
            request with
            {
                Attachments = null,
            },
        ];
        foreach (var other in others)
        {
            await Fails(() => ana.SendEmail(other, preview.Approval), "message_approval_changed", 409);
        }
        await Fails(() => ana.SendEmail(request, new('0', 32)), "message_approval_changed", 409);
        // The approval of one user is worth nothing to another.
        var bob = app.User();
        await bob.Mailbox("bob@example.test");
        await Fails(() => bob.SendEmail(request, preview.Approval), "message_approval_changed", 409);
        Assert.Equal(0, app.Gmail.Count(Upload));

        var sent = await ana.SendEmail(request, preview.Approval);
        var again = await ana.SendEmail(request, preview.Approval);
        Assert.Equal((sent.MessageId, sent.ThreadId), (again.MessageId, again.ThreadId));
        // It is used up and never counts for other words, so nobody hears that these went out.
        await Fails(() => ana.SendEmail(others[0], preview.Approval), "message_approval_changed", 409);
        Assert.Single(mailbox.Sent);

        // The same words can be sent again on purpose.
        var next = await ana.PreviewEmail(request);
        Assert.NotEqual(preview.Approval, next.Approval);
        await ana.SendEmail(request, next.Approval);
        await ana.SendEmail(request);
        Assert.Equal(3, mailbox.Sent.Length);
        Assert.Equal(3, (await ana.Threads()).Items.Length);
    }

    // ---- when the answer of the mailbox is missing ----

    // The mailbox took the email and nobody heard of it. It is looked for and never sent again.
    [PlanningFact]
    public async Task AnEmailWithoutAnAnswerIsFoundAmongTheSentOnes()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var preview = await ana.PreviewEmail(Short);
        app.Gmail.Lose(Upload);
        var error = await Fails(() => ana.SendEmail(Short, preview.Approval), "email_send_unconfirmed", 502);
        Assert.Equal(MessageStates.Unknown, error.Details!["state"]);
        var id = (Guid)error.Details["messageId"]!;
        // Whoever tries again with the same approval gets the same answer and sends nothing.
        await Fails(() => ana.SendEmail(Short, preview.Approval), "email_send_unconfirmed", 502);
        Assert.Equal(1, app.Gmail.Count(Upload));
        Assert.Equal(MessageStates.Unknown, (await ana.Do(service => service.Delivery(id, default))).State);

        await app.Pass(TimeSpan.FromMinutes(2));
        var message = await ana.Do(service => service.Message(id, default));
        var mail = Assert.Single(mailbox.Sent);
        Assert.Equal(
            (MessageStates.Sent, null, mail.Id),
            (message.State, message.Reason, message.Email!.RemoteId)
        );
        Assert.Equal(MessageStates.Sent, (await ana.SendEmail(Short, preview.Approval)).State);
        await app.Look();
        await app.Pass(TimeSpan.FromDays(3));
        Assert.Equal(1, app.Gmail.Count(Upload));
        Assert.Single((await ana.Thread(mail)).Messages);
    }

    // The request never arrived, which nobody can tell from here. The user decides in the end.
    [PlanningFact]
    public async Task AnEmailThatNobodyFindsWaitsForTheUser()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        app.Gmail.Drop(Upload);
        var error = await Fails(() => ana.SendEmail(Short), "email_send_unconfirmed", 502);
        var id = (Guid)error.Details!["messageId"]!;
        for (var hour = 0; hour < 12; hour++)
        {
            await app.Pass(TimeSpan.FromHours(12));
        }
        var message = await ana.Do(service => service.Message(id, default));
        Assert.Equal((MessageStates.Unknown, true), (message.State, message.NeedsReview));
        Assert.True((await ana.Thread(message.ThreadId!.Value)).Thread.NeedsReview);
        Assert.Equal(1, app.Gmail.Count(Upload));
        Assert.Empty(mailbox.Sent);
        Assert.Contains("messages_send", await ana.Actions());
    }

    // A mailbox that is busy certainly did not take it, so it is asked again later.
    [PlanningFact]
    public async Task ABusyMailboxIsAskedAgainAndARefusalIsFinal()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        app.Gmail.Refuse(Upload, HttpStatusCode.TooManyRequests);
        var sent = await ana.SendEmail(Short with { Attachments = [new("a.txt", Text: "one")] });
        Assert.Equal((MessageStates.Pending, "email_busy"), (sent.State, sent.Reason));
        Assert.Equal(1, await Stored(app, ana));
        await app.Tick();
        Assert.Empty(mailbox.Sent);
        await app.Pass(TimeSpan.FromSeconds(31));
        Assert.Equal("a.txt", Assert.Single(Assert.Single(mailbox.Sent).Files).Name);
        var message = await ana.Do(service => service.Message(sent.MessageId!.Value, default));
        Assert.Contains(message.State, new[] { MessageStates.Accepted, MessageStates.Sent });
        Assert.Null(message.Reason);
        Assert.Equal(0, await Stored(app, ana));

        app.Gmail.Refuse(Upload, HttpStatusCode.BadRequest);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => ana.SendEmail(Short));
        Assert.Equal(MessageStates.Failed, error.Details!["state"]);
        var refused = await ana.Do(service => service.Message((Guid)error.Details["messageId"]!, default));
        Assert.Equal((MessageStates.Failed, error.Message), (refused.State, refused.Reason));
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Single(mailbox.Sent);
        Assert.Equal(3, app.Gmail.Count(Upload));
    }

    // The process stopped after the mailbox took the email and before that was saved.
    [PlanningFact]
    public async Task AProcessThatStoppedFindsWhatItSent()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var sent = await ana.SendEmail(Short);
        await app.Database.Maintain(
            $"""
            update messages.dispatches set state = 'sending' where id = '{sent.MessageId:D}';
            update messages.attempts set status = 'created', external_id = null, checks = 0,
                next_check_utc = created_utc + interval '2 minutes' where dispatch_id = '{sent.MessageId:D}';
            update messages.emails set external_id = null, thread_id = null where id = '{sent.MessageId:D}';
            update messages.messages set state = 'pending', accepted_utc = null where id = '{sent.MessageId:D}';
            update messages.conversations set thread_id = null where id = '{sent.ThreadId:D}';
            """
        );
        await app.Pass(TimeSpan.FromMinutes(3));
        var message = await ana.Do(service => service.Message(sent.MessageId!.Value, default));
        Assert.Equal((MessageStates.Sent, mailbox.Sent[0].Id), (message.State, message.Email!.RemoteId));
        await app.Look();
        Assert.Equal(1, app.Gmail.Count(Upload));
        Assert.Single(Assert.Single((await ana.Threads()).Items).People);
    }

    [PlanningFact]
    public async Task TwoWorkersSendOneEmail()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        for (var index = 0; index < 5; index++)
        {
            app.Gmail.Refuse(Upload, HttpStatusCode.TooManyRequests);
            await ana.SendEmail(Short with { Subject = $"Lunch {index}" });
        }
        Assert.Empty(mailbox.Sent);
        await using var other = app.Another();
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await Task.WhenAll(app.Tick(), other.Tick(), app.Tick(), other.Tick());
        Assert.Equal(
            Enumerable.Range(0, 5).Select(index => $"Lunch {index}"),
            mailbox.Sent.Select(mail => mail.Subject).Order()
        );
    }

    // What waits is looked at again right before it goes out.
    [PlanningFact]
    public async Task WhatWaitedTooLongOrLostItsAccountIsNotSent()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        async Task<Guid> Waits(string subject)
        {
            app.Gmail.Refuse(Upload, HttpStatusCode.TooManyRequests);
            var sent = await ana.SendEmail(
                Short with
                {
                    Subject = subject,
                    Attachments = [new("a.txt", Text: "a")],
                }
            );
            Assert.Equal(MessageStates.Pending, sent.State);
            return sent.MessageId!.Value;
        }
        async Task<(string, string?, bool)> Of(Guid id)
        {
            var message = await ana.Do(service => service.Message(id, default));
            var thread = await ana.Thread(message.ThreadId!.Value);
            return (message.State, message.Reason, thread.Thread.NeedsReview);
        }

        var late = await Waits("Late");
        app.Clock.Advance(TimeSpan.FromHours(25));
        await app.Tick();
        Assert.Equal((MessageStates.Expired, "too_late", true), await Of(late));

        var lost = await Waits("Lost");
        app.Connections.Disconnect(ana.Id, "google");
        await app.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal((MessageStates.Failed, "email_disconnected", true), await Of(lost));
        app.Connections.Connect(ana.Id, "google", MessageOwner.Address, true, mailbox.Token);

        // While the installation is held after a restore, everything waits.
        var held = await Waits("Held");
        await app.Database.Maintain("update messages.installation set held_utc = now();");
        await app.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal((MessageStates.Pending, "stopped", false), await Of(held));
        await app.Database.Maintain("update messages.installation set held_utc = null;");
        await app.Pass(TimeSpan.FromMinutes(6));
        Assert.Equal("Held", Assert.Single(mailbox.Sent).Subject);

        // The sealed file is gone or was changed, so exactly what was ordered cannot go out.
        var broken = await Waits("Broken");
        await app.Store.DeletePrefix($"messages/{ana.Id:N}/", default);
        await app.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal((MessageStates.Failed, "email_file_missing", true), await Of(broken));
        Assert.Single(mailbox.Sent);
        Assert.Equal(0, await Stored(app, ana));
    }

    // ---- who may do what ----

    // Whoever may only send writes to people and sees nothing of what the mailbox holds.
    [PlanningFact]
    public async Task AnAssistantDoesOnlyWhatTheUserAllowed()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var plan = Plan(mailbox);
        await app.Look();
        var id = (await ana.Message(plan))!.Id;
        async Task Missing(string scope, Func<Task> act)
        {
            var error = await Fails(act, "insufficient_scope", 403);
            Assert.Equal(scope, error.Details!["requiredScope"]);
        }
        Task<T> Sender<T>(Func<IMessagesService, Task<T>> act) => ana.Do(act, "Claude", McpScopes.EmailSend);

        var sent = await Sender(service => service.SendMessage(new(Short), default));
        Assert.Null(sent.Message);
        var reply = await Sender(service => service.Reply(new(id), new("Yes."), default));
        Assert.Equal((MessageStates.Accepted, null), (reply.State, reply.Message));
        Assert.Equal(
            "Claude",
            (await ana.Do(service => service.Message(reply.MessageId!.Value, default))).Agent
        );
        // Its own preview holds only its own words.
        Assert.NotNull(
            (await Sender(service => service.SendMessage(new(Short, Preview: true), default))).Message
        );
        await Missing(McpScopes.EmailRead, () =>
            Sender(service => service.Reply(new(id), new("Yes.", Preview: true), default))
        );
        await Missing(McpScopes.EmailRead, () =>
            Sender(service => service.Forward(new(id), new(["x@example.test"], Preview: true), default))
        );
        await Missing(McpScopes.EmailRead, () =>
            Sender(service =>
                service.SendMessage(
                    new(Short with { Attachments = [new(RemoteId: plan.Id, PartId: "1")] }, Preview: true),
                    default
                )
            )
        );
        await Missing(McpScopes.EmailRead, () => Sender(service => service.Message(id, default)));
        await Missing(McpScopes.EmailRead, () =>
            Sender(service => service.Search(new("plan", "mailbox"), default))
        );
        await Missing(McpScopes.EmailWrite, () =>
            Sender(service => service.CreateDraft(new(new("Text.", "Plan")), default))
        );

        foreach (var scope in new[] { McpScopes.EmailRead, McpScopes.EmailWrite, McpScopes.SmsSend })
        {
            await Missing(McpScopes.EmailSend, () =>
                ana.Do(service => service.SendMessage(new(Short), default), "Claude", scope)
            );
            await Missing(McpScopes.EmailSend, () =>
                ana.Do(service => service.Reply(new(id), new("Yes."), default), "Claude", scope)
            );
            await Missing(McpScopes.EmailSend, () =>
                ana.Do(service => service.Forward(new(id), new(["x@example.test"]), default), "Claude", scope)
            );
        }
        Assert.Equal(2, mailbox.Sent.Length);
    }

    // The conversation ends up where the mailbox puts it, also when the user names a task for it.
    [PlanningFact]
    public async Task AnEmailBelongsToTheRecordThatItNames()
    {
        await using var app = await Start(database);
        var ana = app.User();
        await ana.Mailbox();
        var visit = await ana.Event("Visit", MessageHarness.Morning.AddDays(2));
        var sent = await ana.SendEmail(Short with { ItemKind = Event, ItemId = visit });
        var thread = (await ana.Thread(sent.ThreadId!.Value)).Thread;
        Assert.Equal((Event, visit, "Lunch"), (thread.ItemKind, thread.ItemId, thread.Title));
        var (_, target, _) = await Last(app, ana);
        Assert.Contains(visit, target);
        Assert.Equal(1, (await ana.Threads(new(ItemKind: Event, ItemId: visit))).Total);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            ana.SendEmail(Short with { ItemKind = Event, ItemId = "gone" })
        );
        Assert.Equal(404, error.Status);
    }
}
