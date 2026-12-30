using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Security.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Email;

// What is read and changed in the mailbox itself. It works without saving any mail here, and it changes only what the user or
// their assistant asked for.
[Collection("planning")]
public sealed class MailboxTests(PlanningDatabase database)
{
    private const string Lee = "Lee Sample <lee@example.test>";
    private const string Csv = "name,total\nSample,2\n";

    private static Task<MessageHarness> Start(PlanningDatabase database) =>
        MessageHarness.Start(database, SmsModes.Disabled);

    private static async Task<EmailSearchPageDto> Search(
        MessageOwner owner,
        MessageSearchRequestDto request
    ) => (await owner.Do(service => service.Search(request with { Source = "mailbox" }, default))).Mailbox!;

    private static async Task Fails(Func<Task> act, string code, int status = 422)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(act);
        Assert.Equal((code, status), (error.Message, error.Status));
    }

    // The newest entry of the log with the new values of its changes.
    private static async Task<(string Action, string Target, Dictionary<string, string?> After)> Last(
        MessageHarness app,
        MessageOwner owner
    )
    {
        var entry = (await app.Activity(owner.Id)).Items[0];
        var changes = await app.Changes(owner.Id, entry.Id);
        return (entry.Action, entry.Target, changes.ToDictionary(item => item.Field, item => item.After));
    }

    // ---- reading ----

    [PlanningFact]
    public async Task ASearchReadsHeadersAndSkipsWhatDisappearedMeanwhile()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox(keep: false);
        var gone = mailbox.Receives(Lee, "Old plan", "One");
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var plan = mailbox.Receives(Lee, "Quarterly plan", "Two");
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        mailbox.Receives("Max <max@example.test>", "Other", "Three");
        app.Gmail.During = call =>
        {
            if (call == $"GET /messages/{gone.Id}" && mailbox.Find(gone.Id) != null)
            {
                mailbox.Delete(gone);
            }
            return Task.CompletedTask;
        };
        var page = await Search(ana, new("from:lee@example.test", LabelIds: ["INBOX"], Limit: 5));
        var found = Assert.Single(page.Messages);
        Assert.Equal(
            (plan.Id, plan.ThreadId, "Quarterly plan", "Lee Sample <lee@example.test>", true, false),
            (found.RemoteId, found.RemoteThreadId, found.Subject, found.From, found.Unread, found.Starred)
        );
        Assert.Equal((ana.Account(), null), (page.AccountId, page.NextPageToken));

        // Page by page, the newest first.
        page = await Search(ana, new("", Limit: 1));
        Assert.Equal("Other", Assert.Single(page.Messages).Subject);
        page = await Search(ana, new("", Limit: 1, PageToken: page.NextPageToken));
        Assert.Equal("Quarterly plan", Assert.Single(page.Messages).Subject);

        await Fails(() => Search(ana, new("", Limit: 51)), "invalid_page");
        await Fails(() => Search(ana, new("subject:\u0007")), "invalid_message");
        await Fails(() => Search(ana, new(new string('a', 501))), "invalid_message");
        await Fails(() => Search(ana, new("", PageToken: "bad token")), "invalid_message");
        await Fails(() => Search(ana, new("", Channel: MessageChannels.Sms)), "invalid_message");
        await Fails(
            () => ana.Do(service => service.Search(new("plan", LabelIds: ["INBOX"]), default)),
            "invalid_message"
        );
        await Fails(
            () => ana.Do(service => service.Search(new("plan", "everywhere"), default)),
            "invalid_message"
        );
        // Nothing was saved, recorded or marked as read.
        Assert.Contains("UNREAD", plan.Labels);
        Assert.Empty((await ana.Threads()).Items);
        Assert.Empty(await ana.Actions());
    }

    [PlanningFact]
    public async Task AMessageNamesItsFilesByPartAndGivesTheirContent()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox(keep: false);
        byte[] scan = [1, 2, 3, 0, 255];
        var plan = mailbox.Receives(
            Lee,
            "Quarterly plan",
            "Could we review it?",
            cc: "cc@example.test",
            files:
            [
                FakeFile.Of("plan.csv", Csv, "text/csv"),
                new("scan.bin", "application/octet-stream", scan),
            ],
            headers: ("Message-ID", "<original-1@example.test>")
        );
        var message = (
            await ana.Do(service => service.ReadMessage(new(RemoteId: plan.Id), default))
        ).Mailbox!;
        Assert.Equal(
            ("Could we review it?", "cc@example.test", null),
            (message.Body, message.Cc, message.MessageId)
        );
        Assert.Equal(new MessageOriginDto("gmail", "original-1@example.test"), message.Origin);
        Assert.Equal(
            [
                new("1", "plan.csv", "text/csv", Csv.Length),
                new EmailAttachmentInfoDto("2", "scan.bin", "application/octet-stream", 5),
            ],
            message.Attachments
        );
        Task<EmailAttachmentContentDto> File(string? remote, string? part) =>
            ana.Email(service => service.Attachment(null, remote, part, null, default));
        var file = await File(plan.Id, "1");
        Assert.Equal((Csv, null, "text/csv"), (file.Text, file.Base64, file.ContentType));
        file = await File(plan.Id, "2");
        Assert.Equal((null, Convert.ToBase64String(scan)), (file.Text, file.Base64));
        await Fails(() => File(plan.Id, "9"), "email_file_missing", 404);
        await Fails(() => File(plan.Id, "../1"), "invalid_message");
        await Fails(() => File(plan.Id, null), "invalid_message");
        await Fails(() => File("gone", "1"), "email_missing", 404);
        await Fails(
            () => ana.Do(service => service.ReadMessage(new(RemoteId: plan.Id + "/attachments"), default)),
            "invalid_message"
        );
        Assert.Contains("UNREAD", plan.Labels);
        Assert.Empty(await ana.Actions());
    }

    // A long conversation shows its newest messages, each cut, and names the earlier ones.
    [PlanningFact]
    public async Task ALongConversationIsReadFromItsEnd()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var first = mailbox.Receives(Lee, "Plan", "Message 0");
        for (var index = 1; index < 25; index++)
        {
            app.Clock.Advance(TimeSpan.FromMinutes(1));
            mailbox.Receives(
                Lee,
                "Re: Plan",
                index == 24 ? new string('a', 20_000) : $"Message {index}",
                first
            );
        }
        await app.Look();
        var thread = (
            await ana.Do(service => service.ReadThread(new(RemoteId: first.ThreadId), 0, default))
        ).Mailbox!;
        Assert.Equal(
            (25, 20, 5),
            (thread.MessageCount, thread.Messages.Length, thread.EarlierRemoteIds.Length)
        );
        Assert.Equal(first.Id, thread.EarlierRemoteIds[0]);
        Assert.Equal("Message 5", thread.Messages[0].Body);
        Assert.InRange(thread.Messages[^1].Body.Length, 8_000, 8_100);
        Assert.EndsWith("[truncated]", thread.Messages[^1].Body, StringComparison.Ordinal);
        // The same message by itself is whole, and it names its copy here.
        var last = mailbox.Mails[^1];
        var message = (
            await ana.Do(service => service.ReadMessage(new(RemoteId: last.Id), default))
        ).Mailbox!;
        Assert.Equal((20_000, (await ana.Message(last))!.Id), (message.Body.Length, message.MessageId));
        await Fails(
            () => ana.Do(service => service.ReadThread(new(RemoteId: "18c0000000000999"), 0, default)),
            "email_missing",
            404
        );
    }

    // The search box of the web app asks for words. What the service would read as an operator is only a word there.
    [PlanningFact]
    public async Task WhatThePersonTypesIsNoOperator()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox(keep: false);
        mailbox.Receives(Lee, "Quarterly plan", "from boss spam x");
        var found = Assert.Single(
            await ana.Email(service => service.Find(new("from:boss \"quarterly plan\" -spam (x)"), default))
        );
        Assert.Equal("Quarterly plan", Assert.Single(found.Messages).Subject);
        app.Gmail.Forget();
        found = Assert.Single(await ana.Email(service => service.Find(new("-:()"), default)));
        Assert.Equal((0, null, false), (found.Messages.Length, found.Problem, found.HasMore));
        Assert.Empty(app.Gmail.Calls);
        // An account that does not answer says so and keeps the rest of the page.
        mailbox.Revoked = true;
        found = Assert.Single(await ana.Email(service => service.Find(new("plan"), default)));
        Assert.Equal("provider_reconnect", found.Problem);
    }

    // ---- changing ----

    [PlanningFact]
    public async Task ReadStarArchiveAndLabelsChangeInOneCall()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var label = mailbox.AddLabel("Projects");
        var first = mailbox.Receives(Lee, "Plan", "One");
        var second = mailbox.Receives(Lee, "Bill", "Two");
        await app.Look();
        app.Gmail.Forget();
        Task<bool> Modify(EmailModifyRequestDto request) =>
            ana.Email(service => service.Modify(request, default));

        await Modify(
            new(RemoteIds: [first.Id], Read: true, Starred: true, Archived: true, AddLabelIds: [label.Id])
        );
        Assert.Equal([label.Id, "STARRED"], first.Labels.Order());
        Assert.Equal(1, app.Gmail.Count("POST"));
        var (action, target, after) = await Last(app, ana);
        Assert.Equal(("messages_modify", $"messages message={first.Id}"), (action, target));
        Assert.Equal(
            ("Plan", "Yes", "Yes", "Yes", "Projects"),
            (after["Subject"], after["Read"], after["Starred"], after["Archived"], after["Added labels"])
        );
        Assert.False(after.ContainsKey("Important"));
        // The copy here follows at once. Reading it here is something else.
        var shown = (await ana.Message(first))!.Email!;
        Assert.Equal((true, true, false), (shown.Seen, shown.Starred, shown.Inbox));
        Assert.Equal(1, (await ana.Thread(first)).Thread.Unread);

        await Modify(new(RemoteIds: [first.Id, second.Id], Read: false));
        Assert.Contains("UNREAD", first.Labels);
        Assert.Equal("messages", (await Last(app, ana)).Target);
        await Modify(new(RemoteThreadId: second.ThreadId, Archived: true, Important: true));
        Assert.Equal(["IMPORTANT", "UNREAD"], second.Labels.Order());
        Assert.Equal($"messages thread={second.ThreadId}", (await Last(app, ana)).Target);

        app.Gmail.Forget();
        EmailModifyRequestDto[] rows =
        [
            new(RemoteIds: [first.Id]),
            new(RemoteIds: [], Read: true),
            new(Read: true),
            new(RemoteIds: [first.Id], RemoteThreadId: first.ThreadId, Read: true),
            new(RemoteIds: [first.Id, first.Id], Read: true),
            new(RemoteIds: [first.Id], AddLabelIds: ["TRASH"]),
            new(RemoteIds: [first.Id], Starred: true, RemoveLabelIds: ["STARRED"]),
            new(RemoteIds: ["../" + first.Id], Read: true),
            new(RemoteIds: [.. Enumerable.Range(0, 101).Select(index => $"m{index}")], Read: true),
        ];
        foreach (var row in rows)
        {
            await Fails(() => Modify(row), "invalid_message");
        }
        Assert.Empty(app.Gmail.Calls);
    }

    // There is no way to delete a message for good.
    [PlanningFact]
    public async Task TrashTakesAMessageOrAConversationAndGivesItBack()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var plan = mailbox.Receives(Lee, "Plan", "One");
        var next = mailbox.Receives(Lee, "Re: Plan", "Two", plan);
        await app.Look();
        Task<bool> Trash(EmailTrashRequestDto request) =>
            ana.Email(service => service.Trash(request, default));
        await Trash(new(true, RemoteId: plan.Id));
        Assert.Contains("TRASH", plan.Labels);
        Assert.DoesNotContain("TRASH", next.Labels);
        Assert.True((await ana.Message(plan))!.Email!.Trashed);
        var (action, target, after) = await Last(app, ana);
        Assert.Equal(
            ("messages_trash", $"messages message={plan.Id}", "Moved to Trash"),
            (action, target, after["Trash"])
        );
        await Trash(new(true, RemoteThreadId: plan.ThreadId));
        Assert.Contains("TRASH", next.Labels);
        await Trash(new(false, RemoteThreadId: plan.ThreadId));
        Assert.DoesNotContain("TRASH", plan.Labels.Concat(next.Labels));
        Assert.Equal("Restored from Trash", (await Last(app, ana)).After["Trash"]);
        Assert.False((await ana.Message(plan))!.Email!.Trashed);
        await Fails(() => Trash(new(true)), "invalid_message");
        await Fails(
            () => Trash(new(true, RemoteId: plan.Id, RemoteThreadId: plan.ThreadId)),
            "invalid_message"
        );
        await Fails(() => Trash(new(true, RemoteId: "gone")), "email_missing", 404);
        Assert.Equal(0, app.Gmail.Count("DELETE"));
    }

    // What the page does with one message, by its ID here.
    [PlanningFact]
    public async Task OneMessageIsChangedInTheMailboxOnPurpose()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var plan = mailbox.Receives(Lee, "Plan", "One");
        await app.Look();
        var id = (await ana.Message(plan))!.Id;
        Task<bool> Change(Guid message, MailboxChangeRequestDto request) =>
            ana.Email(service => service.Change(message, request, default));

        // Reading it here says nothing to the mailbox.
        var thread = (await ana.Thread(plan)).Thread.Id;
        app.Gmail.Forget();
        await ana.Do(service => service.ChangeThread(thread, new(Read: true), default));
        Assert.Empty(app.Gmail.Calls);
        Assert.Contains("UNREAD", plan.Labels);

        await Change(id, new(Read: true, Starred: true));
        Assert.Equal(["INBOX", "STARRED"], plan.Labels.Order());
        await Change(id, new(Archived: true, Trashed: true));
        Assert.Equal(["STARRED", "TRASH"], plan.Labels.Order());
        await Change(id, new(Trashed: false, Archived: false));
        Assert.Equal(["INBOX", "STARRED"], plan.Labels.Order());
        await Fails(() => Change(id, new()), "invalid_message");
        await Fails(() => Change(Guid.NewGuid(), new(Read: true)), "message_missing", 404);
        var bob = app.User();
        await bob.Mailbox("bob@example.test");
        await Fails(
            () => bob.Email(service => service.Change(id, new(Read: true), default)),
            "message_missing",
            404
        );
    }

    [PlanningFact]
    public async Task OnlyLabelsThatTheUserMadeCanChange()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        mailbox.AddLabel("Projects");
        mailbox.AddLabel("Archive");
        var labels = await ana.Email(service => service.Labels(null, default));
        // Those of the service come first, then the user's own by name.
        Assert.Equal(
            ["Archive", "Projects"],
            labels.Where(label => label.Type == "user").Select(label => label.Name)
        );
        Assert.Equal("system", labels[0].Type);

        var id = await ana.Email(service =>
            service.CreateLabel(
                new("Projects/2027", BackgroundColor: "#16a766", TextColor: "#ffffff"),
                default
            )
        );
        var made = mailbox.Labels.Single(label => label.Id == id);
        Assert.Equal(("Projects/2027", ("#ffffff", "#16a766")), (made.Name, made.Color!.Value));
        var (action, target, after) = await Last(app, ana);
        Assert.Equal(
            ("messages_label_create", $"messages label={id}", "#ffffff on #16a766"),
            (action, target, after["Colour"])
        );
        await Fails(
            () => ana.Email(service => service.CreateLabel(new("Projects/2027"), default)),
            "email_label_exists",
            409
        );
        await ana.Email(service => service.UpdateLabel(id, new(Name: "Projects 2027"), default));
        Assert.Equal(("Projects 2027", ("#ffffff", "#16a766")), (made.Name, made.Color!.Value));
        var entry = (await app.Activity(ana.Id)).Items[0];
        var change = (await app.Changes(ana.Id, entry.Id)).Single(item => item.Field == "Name");
        Assert.Equal(("Projects/2027", "Projects 2027"), (change.Before, change.After));
        await ana.Email(service => service.DeleteLabel(id, null, default));
        Assert.DoesNotContain(made, mailbox.Labels);
        Assert.Equal("messages_label_delete", (await ana.Actions())[0]);

        app.Gmail.Forget();
        await Fails(
            () => ana.Email(service => service.DeleteLabel("INBOX", null, default)),
            "invalid_email_label"
        );
        await Fails(
            () => ana.Email(service => service.UpdateLabel("STARRED", new(Name: "Starred"), default)),
            "invalid_email_label"
        );
        await Fails(
            () => ana.Email(service => service.UpdateLabel(id, new(), default)),
            "invalid_email_label"
        );
        foreach (
            var request in new EmailLabelCreateRequestDto[]
            {
                new(" Projects"),
                new("a//b"),
                new("Projects", BackgroundColor: "#16a766"),
            }
        )
        {
            await Fails(
                () => ana.Email(service => service.CreateLabel(request, default)),
                "invalid_email_label"
            );
        }
        Assert.Empty(app.Gmail.Calls);
    }

    // ---- who may do what ----

    // Changing a mailbox takes a permission of its own at Google. Reading and sending work without it.
    [PlanningFact]
    public async Task ChangingAMailboxNeedsThePermissionForIt()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox(manage: false, keep: false);
        var plan = mailbox.Receives(Lee, "Plan", "One");
        app.Gmail.Forget();
        Func<Task>[] acts =
        [
            () => ana.Email(service => service.Modify(new(RemoteIds: [plan.Id], Read: true), default)),
            () => ana.Email(service => service.Trash(new(true, RemoteId: plan.Id), default)),
            () => ana.Email(service => service.CreateLabel(new("Projects"), default)),
            () => ana.Email(service => service.UpdateLabel("Label_1", new(Name: "Projects"), default)),
            () => ana.Email(service => service.DeleteLabel("Label_1", null, default)),
            () => ana.Do(service => service.UpdateDraft(new(RemoteId: "r-1"), new(new(0, "Text.")), default)),
        ];
        foreach (var act in acts)
        {
            await Fails(act, "email_modify_denied");
        }
        Assert.Empty(app.Gmail.Calls);
        Assert.Empty(await ana.Actions());
        Assert.Equal(
            "Plan",
            (await ana.Do(service => service.ReadMessage(new(RemoteId: plan.Id), default))).Mailbox!.Subject
        );
        await ana.SendEmail(new(["lee@example.test"], "Hello", "Hi"));
        app.Connections.Disconnect(ana.Id, "google");
        await Fails(
            () => ana.Do(service => service.ReadMessage(new(RemoteId: plan.Id), default)),
            "email_disconnected"
        );
    }

    [PlanningFact]
    public async Task EachOperationAsksForItsOwnScope()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var plan = mailbox.Receives(Lee, "Plan", "One", files: [FakeFile.Of("a.txt", "one")]);
        await app.Look();
        var id = (await ana.Message(plan))!.Id;
        string[] all =
        [
            McpScopes.EmailRead,
            McpScopes.EmailWrite,
            McpScopes.EmailSend,
            McpScopes.SmsRead,
            McpScopes.SmsWrite,
            McpScopes.SmsSend,
        ];
        (string Scope, Func<string[], Task> Act)[] rows =
        [
            (McpScopes.EmailRead, scopes =>
                ana.Do(service => service.Search(new("plan", "mailbox"), default), "Claude", scopes)
            ),
            (McpScopes.EmailRead, scopes =>
                ana.Do(service => service.ReadMessage(new(RemoteId: plan.Id), default), "Claude", scopes)
            ),
            (McpScopes.EmailRead, scopes =>
                ana.Do(service => service.ReadMessage(new(id), default), "Claude", scopes)
            ),
            (McpScopes.EmailRead, scopes =>
                ana.Do(
                    service => service.ReadThread(new(RemoteId: plan.ThreadId), 0, default),
                    "Claude",
                    scopes
                )
            ),
            (McpScopes.EmailRead, scopes =>
                ana.Do(service => service.FindDrafts(new(Mailbox: true), default), "Claude", scopes)
            ),
            (McpScopes.EmailRead, scopes =>
                ana.Email(service => service.Labels(null, default), "Claude", scopes)
            ),
            (McpScopes.EmailRead, scopes =>
                ana.Email(service => service.Attachment(null, plan.Id, "1", null, default), "Claude", scopes)
            ),
            (McpScopes.EmailRead, scopes =>
                ana.Email(service => service.Find(new("plan"), default), "Claude", scopes)
            ),
            (McpScopes.EmailWrite, scopes =>
                ana.Email(
                    service => service.Modify(new(RemoteIds: [plan.Id], Starred: true), default),
                    "Claude",
                    scopes
                )
            ),
            (McpScopes.EmailWrite, scopes =>
                ana.Email(
                    service => service.CreateLabel(new($"Label {scopes.Length}"), default),
                    "Claude",
                    scopes
                )
            ),
        ];
        foreach (var (scope, act) in rows)
        {
            app.Gmail.Forget();
            var error = await Assert.ThrowsAsync<ApiErrorException>(() => act([.. all.Except([scope])]));
            Assert.Equal(
                ("insufficient_scope", 403, scope),
                (error.Message, error.Status, (string)error.Details!["requiredScope"]!)
            );
            Assert.Empty(app.Gmail.Calls);
            await act([scope]);
        }
        // An assistant that reads marks nothing as read, here or there.
        Assert.Contains("UNREAD", plan.Labels);
        Assert.Equal(1, (await ana.Thread(plan)).Thread.Unread);
    }
}
