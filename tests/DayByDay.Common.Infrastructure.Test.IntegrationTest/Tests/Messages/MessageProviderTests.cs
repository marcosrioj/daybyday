using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Messages.Common.Persistence.Keys;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// Another service beside Gmail, which can do less. Everything that it needs is a class and its registration: Messages asks
// what it can do, keeps its accounts apart and never puts one in the place of another.
[Collection("planning")]
public sealed class MessageProviderTests(PlanningDatabase database)
{
    private const string Sam = "Sam Guest <sam@example.test>";
    private const string Other = "ana" + Postbox.Domain;

    // A service that only sends, such as the outgoing server of a company. Its class has nothing about anything else.
    private sealed class Outbound(PostboxServer server) : IEmailSender
    {
        public const string ProviderId = "outbound";

        public string Id => ProviderId;

        public string Source => "outbound";

        public string? WebLink(string email, string threadId) => null;

        public Task<EmailSent> Send(
            string token,
            byte[] message,
            CancellationToken ct,
            string? threadId = null
        ) => new Postbox(server).Send(token, message, ct, threadId);

        public Task<EmailItem?> FindSent(
            string token,
            string reference,
            DateTimeOffset since,
            CancellationToken ct
        ) => new Postbox(server).FindSent(token, reference, since, ct);
    }

    private static void AddOutbound(IServiceCollection services) =>
        services.AddScoped<IEmailProvider, Outbound>();

    private static async Task<ApiErrorException> Fails(Func<Task> act, string code, int status = 409)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(act);
        Assert.Equal((code, status), (error.Message, error.Status));
        return error;
    }

    // The mailboxes of both services give the same IDs, the same person writes to both, and both say the same thing.
    [PlanningFact]
    public async Task TwoServicesShareIdsAndPeopleAndNothingElse()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);
        var ana = app.User();
        var gmail = await ana.Mailbox();
        var postbox = await ana.Mailbox(Other);
        var first = gmail.Receives(Sam, "Lunch", "At one?");
        var second = postbox.Receives(Sam, "Lunch", "At two?");
        Assert.Equal((first.Id, first.ThreadId), (second.Id, second.ThreadId));
        await app.Look();
        var threads = (await ana.Threads()).Items;
        Assert.Equal(["ana@example.test", Other], threads.Select(thread => thread.Account!.Label).Order());
        // It is one person who takes part in two conversations.
        Assert.Single(threads.Select(thread => thread.ParticipantId).Distinct());
        var (mine, theirs) = (
            threads.Single(thread => thread.Account!.Id == ana.Account()),
            threads.Single(thread => thread.Account!.Id == ana.Account(Other))
        );
        Assert.Equal(("At one?", "At two?"), (mine.LastText, theirs.LastText));
        Assert.Equal(
            [mine.Id],
            (await ana.Threads(new(AccountId: ana.Account()))).Items.Select(thread => thread.Id)
        );

        // An answer stays in the account in which its message is.
        var asked = (await ana.Thread(theirs.Id)).Messages[0].Id;
        var answer = await ana.Do(service => service.Reply(new(asked), new("Two is fine."), default));
        Assert.Equal((MessageStates.Accepted, theirs.Id), (answer.State, answer.ThreadId!.Value));
        Assert.Equal((0, 1), (gmail.Sent.Length, postbox.Sent.Length));
        Assert.Equal(Other, postbox.Sent[0].From);
        Assert.Equal(second.ThreadId, postbox.Sent[0].ThreadId);

        // What one mailbox says about a message changes nothing in the other.
        gmail.Change(first, ["STARRED"], ["UNREAD"]);
        postbox.Delete(second);
        await app.Look();
        var (kept, gone) = (
            (await ana.Thread(mine.Id)).Messages[0].Email!,
            (await ana.Thread(theirs.Id)).Messages[0].Email!
        );
        Assert.Equal((true, true, false), (kept.Seen, kept.Starred, kept.Missing));
        Assert.Equal((false, false, true), (gone.Seen, gone.Starred, gone.Missing));
        // Only Gmail has a page that a link can lead to.
        Assert.NotNull(kept.Link);
        Assert.Null(gone.Link);

        // A name that both services gave needs its account.
        var error = await Fails(
            () => ana.Do(service => service.ReadMessage(new(RemoteId: first.Id), default)),
            "message_account_required"
        );
        var choices = Assert.IsType<MessageAccountDto[]>(error.Details!["choices"]);
        Assert.Equal(["ana@example.test", Other], choices.Select(choice => choice.Label).Order());
        Assert.Equal("accountId", error.Details["field"]);
        var read = await ana.Do(service =>
            service.ReadMessage(new(RemoteId: first.Id, AccountId: ana.Account()), default)
        );
        Assert.Equal("At one?", read.Mailbox!.Body);
        await Fails(
            () =>
                ana.Do(service =>
                    service.ReadMessage(new(RemoteId: second.Id, AccountId: ana.Account(Other)), default)
                ),
            "email_missing",
            404
        );
    }

    // The same message sorted in two services is two sources, and each one makes one record.
    [PlanningFact]
    public async Task ARecordNamesTheServiceOfItsMessage()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);
        var ana = app.User();
        foreach (var address in new[] { MessageOwner.Address, Other })
        {
            var mailbox = await ana.Mailbox(address);
            await ana.Allow(
                settings => settings with { Sorting = true, Creation = PreferenceEntry.Automatic },
                ana.Account(address)
            );
            new EmailRoute(app, ana, mailbox).Decides(
                "task",
                title: $"Send the file to {(address == Other ? "Lee" : "Max")}"
            );
            mailbox.Receives(
                Sam,
                $"A file from {address}",
                "Please send it.",
                headers: ("Message-ID", "<same@example.test>")
            );
            await app.Look();
        }
        Assert.Equal(
            ["Send the file to Lee", "Send the file to Max"],
            (await ana.Todos()).Select(task => task.Title).Order()
        );
        Assert.Equal(2, app.OpenAi.Prompts.Count);
    }

    [PlanningFact]
    public async Task TheSenderIsNamedWhenThereAreSeveral()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);
        var ana = app.User();
        await Fails(() => ana.SendEmail(new(["sam@example.test"], "Hello", "Hi")), "email_disconnected", 422);
        var gmail = await ana.Mailbox();
        // The only one needs no name.
        Assert.Equal(
            MessageStates.Accepted,
            (await ana.SendEmail(new(["sam@example.test"], "One", "Hi"))).State
        );
        var postbox = await ana.Mailbox(Other);
        await Fails(() => ana.SendEmail(new(["sam@example.test"], "Two", "Hi")), "message_account_required");
        await Fails(
            () => ana.PreviewEmail(new(["sam@example.test"], "Two", "Hi")),
            "message_account_required"
        );
        await Fails(
            () =>
                ana.Do(service =>
                    service.CreateDraft(new(Email: new("Hi", "Two", ["sam@example.test"])), default)
                ),
            "message_account_required"
        );
        await Fails(
            () => ana.SendEmail(new(["sam@example.test"], "Two", "Hi", AccountId: Guid.NewGuid())),
            "message_account_missing",
            404
        );
        Assert.Equal((1, 0), (gmail.Sent.Length, postbox.Sent.Length));
        var preview = await ana.PreviewEmail(
            new(["sam@example.test"], "Two", "Hi", AccountId: ana.Account(Other))
        );
        Assert.Equal((Other, Postbox.ProviderId), (preview.From, preview.Account.Provider));
        // The approval is for this sender. Another one is another message.
        await Fails(
            () =>
                ana.SendEmail(
                    new(["sam@example.test"], "Two", "Hi", AccountId: ana.Account()),
                    preview.Approval
                ),
            "message_approval_changed"
        );
        var sent = await ana.SendEmail(
            new(["sam@example.test"], "Two", "Hi", AccountId: ana.Account(Other)),
            preview.Approval
        );
        Assert.Equal((MessageStates.Accepted, 1, 1), (sent.State, gmail.Sent.Length, postbox.Sent.Length));
        // A message brings its account along, and nobody can put another one in its place.
        var here = new MessageRefDto(sent.MessageId, AccountId: ana.Account());
        foreach (
            var act in new Func<Task>[]
            {
                () => ana.Do(service => service.Reply(here, new("And one more thing."), default)),
                () => ana.Do(service => service.Forward(here, new(["lee@example.test"]), default)),
            }
        )
        {
            Assert.Equal("accountId", (await Fails(act, "invalid_message", 422)).Details!["field"]);
        }
        await Fails(
            () =>
                ana.Do(service =>
                    service.CreateDraft(
                        new(Email: new("One more", ReplyToId: sent.MessageId, AccountId: ana.Account())),
                        default
                    )
                ),
            "message_account_mismatch"
        );
        Assert.Equal((1, 1), (gmail.Sent.Length, postbox.Sent.Length));
    }

    [PlanningFact]
    public async Task WhatAServiceCannotDoIsSaidAndNeverTried()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);
        var ana = app.User();
        await ana.Mailbox();
        var postbox = await ana.Mailbox(Other);
        var mail = postbox.Receives(Sam, "Lunch", "At two?");
        await app.Look();
        var shown = await ana.Shown(Other);
        Assert.Equal(
            ["send", "reply", "forward", "drafts", "attachments", "search", "capture", "import", "reminders"],
            shown.Can
        );
        Assert.Equal(
            [("labels", "unsupported"), ("organize", "unsupported"), ("trash", "unsupported")],
            shown.Blocked.Select(item => (item.Name, item.Reason))
        );
        Assert.Empty((await ana.Shown()).Blocked);
        Assert.Null(shown.WatchedUntilUtc);

        var account = ana.Account(Other);
        var saved = (await ana.Message(mail))!.Id;
        var before = app.Postbox.Calls;
        var labels = string.Join(' ', mail.Labels);
        Func<IMailboxService, Task>[] refused =
        [
            service => service.Labels(account, default),
            service => service.CreateLabel(new("Trips", account), default),
            service => service.UpdateLabel("Label_1", new(account, "Trips"), default),
            service => service.DeleteLabel("Label_1", account, default),
            service => service.Modify(new(account, [mail.Id], Starred: true), default),
            service => service.Modify(new(account, RemoteThreadId: mail.ThreadId, Read: true), default),
            service => service.Trash(new(true, account, mail.Id), default),
            service => service.Change(saved, new(Starred: true), default),
            service => service.Change(saved, new(Trashed: true), default),
        ];
        foreach (var agent in new[] { null, "Sample assistant" })
        {
            foreach (var act in refused)
            {
                var error = await Fails(
                    () =>
                        ana.Email(
                            async service =>
                            {
                                await act(service);
                                return true;
                            },
                            agent
                        ),
                    "message_unsupported"
                );
                Assert.Equal("accountId", error.Details!["field"]);
                Assert.Contains(Postbox.ProviderId, (string)error.Details["reason"]!);
            }
            await Fails(
                () =>
                    ana.Do(
                        service => service.FindDrafts(new(Mailbox: true, AccountId: account), default),
                        agent
                    ),
                "message_unsupported"
            );
            await Fails(
                () =>
                    ana.Do(
                        service => service.ReadDraft(new(RemoteId: "r-1", AccountId: account), default),
                        agent
                    ),
                "message_unsupported"
            );
        }
        Assert.Equal(before, app.Postbox.Calls);
        Assert.Equal(labels, string.Join(' ', mail.Labels));
        // What is refused is no action, so the log holds nothing of it.
        Assert.DoesNotContain(await ana.Actions(), action =>
            action.StartsWith("messages_modify", StringComparison.Ordinal)
        );
    }

    // A draft for a service that keeps none is kept here alone. Everything else about it is the same.
    [PlanningFact]
    public async Task ADraftNeedsNoServiceThatKeepsDrafts()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);
        var ana = app.User();
        var postbox = await ana.Mailbox(Other);
        var draft = await ana.Do(service =>
            service.CreateDraft(
                new(
                    Email: new("Hello", "Plan", ["sam@example.test"], Attachments: [new("a.txt", Text: "a")])
                ),
                default
            )
        );
        Assert.Empty(postbox.Mails);
        var shown = await ana.Do(service => service.Message(draft.Id, default));
        Assert.Null(shown.Email!.RemoteDraftId);
        var changed = await ana.Do(service =>
            service.UpdateDraft(
                new(draft.Id),
                new(Email: new(draft.Version, "Hello again", To: ["sam@example.test"])),
                default
            )
        );
        var sent = await ana.Do(service =>
            service.SendDraft(new(draft.Id), new(changed.Preview!.Email!.Approval), default)
        );
        Assert.Equal(MessageStates.Accepted, sent.State);
        var mail = Assert.Single(postbox.Sent);
        Assert.Equal(("Plan", "a.txt"), (mail.Subject, Assert.Single(mail.Files).Name));
        Assert.Contains("Hello again", mail.Text);
    }

    // A message waits or ends with its own account. It never leaves through another one that happens to work.
    [PlanningFact]
    public async Task AMessageNeverTakesAnotherWay()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);
        var ana = app.User();
        var gmail = await ana.Mailbox();
        var postbox = await ana.Mailbox(Other);
        var visit = await ana.Event("Visit", app.Clock.Now.AddHours(3));
        await ana.Do(service =>
            service.SetReminder(
                ConversationEntry.Event,
                visit,
                new(true, 60, MessageChannels.Email, ana.Account(Other)),
                default
            )
        );
        app.Connections.Disconnect(ana.Id, Postbox.ProviderId);
        for (var hour = 0; hour < 5; hour++)
        {
            await app.Pass(TimeSpan.FromMinutes(45));
        }
        Assert.Empty(gmail.Sent);
        Assert.Empty(postbox.Sent);
        await Fails(
            () => ana.SendEmail(new(["sam@example.test"], "Hi", "Hi", AccountId: ana.Account(Other))),
            "message_account_missing",
            404
        );
        Assert.Empty(gmail.Sent);
    }

    [PlanningFact]
    public async Task AServiceThatOnlySendsNeedsNothingElse()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled, AddOutbound);
        var ana = app.User();
        const string address = "ana@company.example.test";
        var mailbox = app.Postbox.Mailbox(address);
        app.Connections.Connect(ana.Id, Outbound.ProviderId, address, true, mailbox.Token);
        var account = MailboxIds.Of(ana.Id, Outbound.ProviderId, address);
        var shown = Assert.Single((await ana.Messages()).Accounts);
        Assert.Equal(["send", "reply", "drafts", "reminders"], shown.Can);
        Assert.All(shown.Blocked, item => Assert.Equal("unsupported", item.Reason));

        var sent = await ana.SendEmail(new(["sam@example.test"], "Hello", "Hi"));
        Assert.Equal(MessageStates.Accepted, sent.State);
        // The conversation is here, although nobody can read the mailbox.
        var thread = await ana.Thread(sent.ThreadId!.Value);
        Assert.Equal(("Hello", "Hi"), (thread.Thread.Title, Assert.Single(thread.Messages).Text));
        Func<Task>[] refused =
        [
            () => ana.Email(service => service.Keep(account, new(true, MessageNotices.Keeping), default)),
            () =>
                ana.Email(service =>
                    service.StartImport(
                        account,
                        new(app.Clock.Now.AddDays(-9), MessageNotices.Keeping),
                        default
                    )
                ),
            () => ana.Do(service => service.Search(new("lunch", "mailbox"), default)),
            () => ana.Do(service => service.ReadMessage(new(RemoteId: mailbox.Sent[0].Id), default)),
            () => ana.Do(service => service.ReadThread(new(RemoteId: mailbox.Sent[0].ThreadId), 0, default)),
        ];
        foreach (var act in refused)
        {
            await Fails(act, "message_unsupported");
        }
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Equal(["send"], app.Postbox.Calls);
    }
}
