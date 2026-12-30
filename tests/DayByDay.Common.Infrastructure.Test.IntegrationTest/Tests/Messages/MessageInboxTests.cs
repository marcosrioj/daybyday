using System.Net;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// One place for text messages and email: the list with its filters and its search, a conversation, the people in it, and what
// an assistant sees of all this.
[Collection("planning")]
public sealed class MessageInboxTests(PlanningDatabase database)
{
    private const string Phone = "+14165550110";
    private const string Lee = "Lee Example <lee@example.test>";
    private const string Agent = "Sample assistant";

    private static async Task<string[]> Titles(MessageOwner owner, MessageThreadQueryDto? query = null) =>
        [.. (await owner.Threads(query)).Items.Select(thread => thread.Title ?? thread.Participant!)];

    // Ana has a phone and a mailbox. Sam texts and Lee writes email, both about the same visit.
    private static async Task<(
        MessageHarness App,
        MessageOwner Ana,
        FakeMailbox Mailbox,
        string Visit
    )> Start(PlanningDatabase database)
    {
        var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Phone);
        return (app, ana, await ana.Mailbox(), await ana.Event("Visit the garden", app.Clock.Now.AddDays(2)));
    }

    [PlanningFact]
    public async Task OneListHoldsBothChannelsWithTheNewestFirst()
    {
        var (app, ana, mailbox, visit) = await Start(database);
        await using var _ = app;
        var sam = await ana.Friend("Sam Guest", "+15145550120");
        await ana.Invite(visit, sam, "Bring a hat");
        await app.Settle();
        var mail = mailbox.Receives(Lee, "The gate", "Which gate is it?");
        await app.Look();
        await app.Pass(TimeSpan.FromMinutes(1));
        await ana.Says("I will be there.", sam);
        await app.Settle();

        Assert.Equal(["Visit the garden", "The gate"], await Titles(ana));
        var items = (await ana.Threads()).Items;
        Assert.Equal([MessageChannels.Sms, MessageChannels.Email], items.Select(thread => thread.Channel));
        Assert.Equal(["simulated", "google"], items.Select(thread => thread.Account!.Provider));
        Assert.Equal(["Sam Guest", "Lee Example"], items.Select(thread => thread.Participant));
        Assert.Equal(["The gate"], await Titles(ana, new(Channel: MessageChannels.Email)));
        Assert.Equal(["Visit the garden"], await Titles(ana, new(Channel: MessageChannels.Sms)));
        Assert.Equal(["The gate"], await Titles(ana, new(AccountId: ana.Account())));
        Assert.Equal(["Visit the garden"], await Titles(ana, new(AccountId: items[0].Account!.Id)));
        Assert.Empty(await Titles(ana, new(AccountId: Guid.NewGuid())));
        Assert.Equal(["Visit the garden", "The gate"], await Titles(ana, new(Unread: true)));
        Assert.Equal(["The gate"], await Titles(ana, new(ParticipantId: items[1].ParticipantId)));
        var page = await ana.Threads(new(Offset: 1, Limit: 1));
        Assert.Equal((2, false, "The gate"), (page.Total, page.HasMore, page.Items.Single().Title));

        // An answer makes the conversation the newest one.
        mailbox.Receives(Lee, "Re: The gate", "Found it.", mail);
        await app.Look();
        Assert.Equal(["The gate", "Visit the garden"], await Titles(ana));
        var status = await ana.Messages();
        Assert.Equal((3, 2), (status.Unread, status.Accounts.Length));

        // Both can be about the same record, and then the record leads to both.
        var thread = (await ana.Thread(mail)).Thread;
        await ana.Link(thread.Id, ConversationEntry.Event, visit);
        Assert.Equal(
            ["The gate", "Visit the garden"],
            await Titles(ana, new(ItemKind: ConversationEntry.Event, ItemId: visit))
        );
        await ana.Link(thread.Id, ConversationEntry.Event, visit, linked: false);
        Assert.Equal(
            ["Visit the garden"],
            await Titles(ana, new(ItemKind: ConversationEntry.Event, ItemId: visit))
        );
        foreach (
            var (query, field) in new (MessageThreadQueryDto, string)[]
            {
                (new(Channel: "fax"), "channel"),
                (new(Limit: 51), "limit"),
                (new(Offset: -1), "offset"),
                (new(ItemKind: ConversationEntry.Event), "itemId"),
                (new(Kind: "other"), "kind"),
            }
        )
        {
            var error = await MessageHarness.Refused("invalid_message", 422, () => ana.Threads(query));
            Assert.Equal(field, error.Details!["field"]);
        }
    }

    // Everything is encrypted in the database, and still a word of any part finds the conversation.
    [PlanningFact]
    public async Task ASearchFindsWhatTheUserRemembers()
    {
        var (app, ana, mailbox, visit) = await Start(database);
        await using var _ = app;
        var ben = app.User();
        (await ben.Mailbox("ben@example.test")).Receives(Lee, "The gate", "For Ben only.");
        var sam = await ana.Friend("Sam Guest", "+15145550120");
        await ana.Invite(visit, sam, "Bring a hat");
        var mail = mailbox.Receives(
            "Zoë Lévesque <zoe@example.test>",
            "Le jardin",
            "Où est la clé du portail?"
        );
        await app.Look();
        await app.Settle();
        foreach (
            var (words, found) in new (string, string[])[]
            {
                ("jardin", ["Le jardin"]),
                ("PORTAIL", ["Le jardin"]),
                ("cle du", ["Le jardin"]),
                ("levesque", ["Le jardin"]),
                ("zoe@example", ["Le jardin"]),
                ("garden", ["Visit the garden"]),
                ("bring a hat", ["Visit the garden"]),
                ("sam", ["Visit the garden"]),
                ("For Ben", []),
                ("umbrella", []),
                ("  ", ["Le jardin", "Visit the garden"]),
            }
        )
        {
            Assert.Equal(found, (await Titles(ana, new(Search: words))).Order());
        }
        // The number of a phone is no word of the list.
        Assert.Empty(await Titles(ana, new(Search: "5145550120")));
        // The title of a record that is linked, also after it got another one.
        await ana.Link((await ana.Thread(mail)).Thread.Id, ConversationEntry.Event, visit);
        Assert.Equal(["Le jardin", "Visit the garden"], (await Titles(ana, new(Search: "garden"))).Order());
        await MessageHarness.Refused("invalid_message", 422, () => ana.Threads(new(Search: new('x', 201))));
        var text = await app.Database.Dump();
        Assert.DoesNotContain("portail", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Lévesque", text, StringComparison.OrdinalIgnoreCase);
    }

    [PlanningFact]
    public async Task ALongConversationIsReadPartByPart()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var first = mailbox.Receives(Lee, "Plan", "Text 1");
        for (var number = 2; number <= 45; number++)
        {
            app.Clock.Advance(TimeSpan.FromSeconds(1));
            mailbox.Receives(Lee, "Re: Plan", $"Text {number}", first);
        }
        await app.Look();
        var id = (await ana.Thread(first)).Thread.Id;
        async Task<(string First, string Last, int Count, bool Earlier)> Part(int offset)
        {
            var part = await ana.Do(service => service.Thread(id, offset, default));
            return (part.Messages[0].Text, part.Messages[^1].Text, part.Messages.Length, part.HasEarlier);
        }
        Assert.Equal(("Text 26", "Text 45", 20, true), await Part(0));
        Assert.Equal(("Text 6", "Text 25", 20, true), await Part(20));
        Assert.Equal(("Text 1", "Text 5", 5, false), await Part(40));
        var none = await ana.Do(service => service.Thread(id, 45, default));
        Assert.Equal((0, false, null), (none.Messages.Length, none.HasEarlier, none.Problem));
        await MessageHarness.Refused("invalid_message", 422, () => Part(-1));
        var error = await MessageHarness.Refused("invalid_message", 422, () =>
            ana.Do(service => service.ReadThread(new(RemoteId: first.ThreadId), 20, default))
        );
        Assert.Contains("earlierRemoteIds", (string)error.Details!["reason"]!);
    }

    // Reading and closing are the user's own marks here. The mailbox is only changed on purpose.
    [PlanningFact]
    public async Task WhatIsReadAndClosedHereStaysAsItIsInTheMailbox()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(Lee, "Plan", "On Friday?");
        await app.Look();
        var id = (await ana.Thread(mail)).Thread.Id;
        app.Gmail.Forget();
        await ana.Do(service =>
            service.ChangeThread(id, new(Read: true, Reviewed: true, Closed: true), default)
        );
        var thread = (await ana.Thread(id)).Thread;
        Assert.Equal((0, false, ConversationEntry.Closed), (thread.Unread, thread.NeedsReview, thread.State));
        Assert.Empty(app.Gmail.Calls);
        Assert.Contains("UNREAD", mail.Labels);
        Assert.True((await ana.Messages()).HasHistory);
        Assert.Empty(await Titles(ana, new(State: "open")));
        Assert.Equal(["Plan"], await Titles(ana, new(State: "closed")));
        await MessageHarness.Refused("invalid_message", 422, () => ana.Threads(new(State: "archived")));
        // It opens again by hand, and also with the next message.
        await ana.Do(service => service.ChangeThread(id, new(Closed: false), default));
        Assert.Equal(ConversationEntry.Open, (await ana.Thread(id)).Thread.State);
        await ana.Do(service => service.ChangeThread(id, new(Closed: true), default));
        mailbox.Receives(Lee, "Re: Plan", "Or on Monday?", mail);
        await app.Look();
        thread = (await ana.Thread(id)).Thread;
        Assert.Equal(
            (1, ConversationEntry.Open, "Or on Monday?"),
            (thread.Unread, thread.State, thread.LastText)
        );
        // What an assistant reads stays unread for the user.
        await ana.Do(service => service.Thread(id, 0, default), Agent);
        await ana.Do(service => service.ReadThread(new(id), 0, default), Agent);
        Assert.Equal(1, (await ana.Thread(id)).Thread.Unread);
    }

    [PlanningFact]
    public async Task ASavedCopyCanGoAndTheMailboxKeepsTheOriginal()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(
            Lee,
            "Plan",
            "On Friday?",
            files: [FakeFile.Of("a.txt", "a", "text/plain")]
        );
        await app.Look();
        var id = (await ana.Thread(mail)).Thread.Id;
        // An answer with a file waits for the mailbox, which has too much to do.
        app.Gmail.Refuse("POST /upload/messages/send", HttpStatusCode.TooManyRequests);
        await ana.Do(service =>
            service.Reply(
                new(ThreadId: id),
                new("Yes.", new(Attachments: [new("b.txt", Text: "b")])),
                default
            )
        );
        Assert.Single(await app.Store.List($"messages/{ana.Id:N}/", default));
        await MessageHarness.Refused("message_thread_missing", 404, () =>
            app.User().Do(service => service.DeleteThread(id, default))
        );

        Assert.True(await ana.Do(service => service.DeleteThread(id, default)));
        Assert.Empty((await ana.Threads()).Items);
        Assert.Empty(await app.Store.List($"messages/{ana.Id:N}/", default));
        Assert.Equal("messages_thread_delete", (await ana.Actions())[0]);
        // The look does not bring it back, what waited is not sent, and a new answer begins the conversation again with itself.
        await app.Look();
        Assert.Empty((await ana.Threads()).Items);
        Assert.Equal(mail, Assert.Single(mailbox.Mails));
        mailbox.Receives(Lee, "Re: Plan", "See you then.", mail);
        await app.Look();
        Assert.Equal(
            "See you then.",
            Assert.Single((await ana.Thread(Assert.Single((await ana.Threads()).Items).Id)).Messages).Text
        );
        await MessageHarness.Refused("message_thread_missing", 404, () =>
            ana.Do(service => service.DeleteThread(id, default))
        );

        // A text message and its costs stay until their time is over.
        var phone = await MessageHarness.Start(database);
        await using var other = phone;
        var ben = await phone.Owner(Phone);
        var sam = await ben.Friend("Sam Guest", "+15145550120");
        var sent = await ben.Invite(await ben.Event("Visit", phone.Clock.Now.AddDays(1)), sam);
        await phone.Settle();
        await MessageHarness.Refused("message_unsupported", 409, () =>
            ben.Do(service => service.DeleteThread(sent.ThreadId, default))
        );
    }

    [PlanningFact]
    public async Task APersonOfAnEmailHasANameAndCanBeRemoved()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives("lee@example.test", "Plan", "On Friday?");
        await app.Look();
        var thread = (await ana.Thread(mail)).Thread;
        Assert.Equal("lee@example.test", thread.Participant);
        var person = thread.ParticipantId!.Value;
        Assert.True(
            await ana.Do(service => service.UpdateParticipant(person, new(1, "Lee from work", "en"), default))
        );
        Assert.Equal("Lee from work", (await ana.Thread(thread.Id)).Thread.Participant);
        await MessageHarness.Refused("revision_conflict", 409, () =>
            ana.Do(service => service.UpdateParticipant(person, new(1, "Other", "en"), default))
        );
        await MessageHarness.Refused("invalid_message", 422, () =>
            ana.Do(service => service.UpdateParticipant(person, new(2, "Lee", "en", "+15145550120"), default))
        );
        // The name that the user gave stays, whatever the next message says.
        mailbox.Receives(Lee, "Re: Plan", "Or on Monday?", mail);
        await app.Look();
        Assert.Equal("Lee from work", (await ana.Thread(thread.Id)).Thread.Participant);

        // Who is removed is no person any more. What they wrote stays, and the next message begins with a new one.
        Assert.True(await ana.Do(service => service.RemoveParticipant(person, default)));
        Assert.Equal(2, (await ana.Thread(thread.Id)).Messages.Length);
        mailbox.Receives(Lee, "Something new", "Hello?");
        await app.Look();
        var next = (await ana.Threads()).Items[0];
        Assert.Equal(("Something new", "Lee Example"), (next.Title, next.Participant));
        Assert.NotEqual(person, next.ParticipantId);
        Assert.Equal(
            ["messages_person_delete", "messages_person_update"],
            (await ana.Actions()).Where(name => name.Contains("person"))
        );
    }

    // One tool serves both channels, and what the assistant may not read is not even counted.
    [PlanningFact]
    public async Task AnAssistantLearnsNothingAboutAChannelItMayNotRead()
    {
        var (app, ana, mailbox, visit) = await Start(database);
        await using var _ = app;
        var sam = await ana.Friend("Sam Guest", "+15145550120");
        await ana.Invite(visit, sam, "Bring a hat");
        await app.Settle();
        await ana.Says("Which gate?", sam);
        await ana.Hears("+15145550199", "A stranger writes.");
        var mail = mailbox.Receives(Lee, "Plan", "On Friday?");
        await app.Look();
        var threads = (await ana.Threads()).Items;
        var text = threads.First(thread => thread.Channel == MessageChannels.Sms);
        var email = threads.Single(thread => thread.Channel == MessageChannels.Email);
        await ana.Draft(new(ConversationEntry.Event, visit, "Another text", sam));

        foreach (
            var (scope, seen, hidden) in new[]
            {
                (McpScopes.EmailRead, email, text),
                (McpScopes.SmsRead, text, email),
            }
        )
        {
            Task<T> Ask<T>(Func<IMessagesService, Task<T>> act) =>
                ana.Do(act, Agent, scope, McpScopes.PlanningRead);
            var list = await Ask(service => service.Threads(new(), default));
            Assert.All(list.Items, thread => Assert.Equal(seen.Channel, thread.Channel));
            Assert.Equal(threads.Count(thread => thread.Channel == seen.Channel), list.Total);
            var status = await Ask(service => service.Status(default));
            Assert.All(status.Accounts, account => Assert.Equal(seen.Channel, account.Account.Channel));
            Assert.Equal([seen.Channel], status.Channels);
            Assert.Equal(
                threads.Where(thread => thread.Channel == seen.Channel).Sum(thread => thread.Unread),
                status.Unread
            );
            Assert.Equal(seen.Channel == MessageChannels.Sms ? 1 : 0, status.Drafts);
            Assert.Equal(seen.Channel == MessageChannels.Sms, status.Sms != null);
            Assert.Empty(
                (await Ask(service => service.Search(new("hat Friday gate"), default))).History!.Items
            );
            var other = seen.Channel == MessageChannels.Sms ? "Friday" : "hat";
            Assert.Empty((await Ask(service => service.Search(new(other), default))).History!.Items);
            Assert.All((await Ask(service => service.Drafts(new(), default))).Items, draft =>
                Assert.Equal(seen.Channel, draft.Channel)
            );

            // An ID is no way around the permission.
            var message = (await ana.Thread(hidden.Id)).Messages[0].Id;
            Func<Task>[] closed =
            [
                () => Ask(service => service.Thread(hidden.Id, 0, default)),
                () => Ask(service => service.ReadThread(new(hidden.Id), 0, default)),
                () => Ask(service => service.Message(message, default)),
                () => Ask(service => service.ReadMessage(new(message), default)),
                () => Ask(service => service.Delivery(message, default)),
                () => Ask(service => service.Threads(new(Channel: hidden.Channel), default)),
                () => Ask(service => service.Search(new("gate", Channel: hidden.Channel), default)),
                () => Ask(service => service.ChangeThread(seen.Id, new(Read: true), default)),
                () => Ask(service => service.Reply(new(ThreadId: seen.Id), new("Hello"), default)),
            ];
            foreach (var act in closed)
            {
                await MessageHarness.Refused("insufficient_scope", 403, act);
            }
        }
        // Whoever may only send learns that there are accounts, and nothing that anybody wrote.
        var sends = await ana.Do(service => service.Status(default), Agent, McpScopes.EmailSend);
        Assert.Equal((0, 0, 0), (sends.Unread, sends.NeedsReview, sends.Drafts));
        Assert.False(sends.HasHistory);
        var account = Assert.Single(sends.Accounts);
        Assert.Equal((MessageChannels.Email, 0), (account.Account.Channel, account.Messages));
        Assert.Contains("send", account.Can);
        Assert.Equal("not_allowed", account.Blocked.Single(item => item.Name == "search").Reason);
        Assert.Equal(mail.Id, (await ana.Message(mail))!.Email!.RemoteId);
    }

    // ---- what is stored beside the rows ----

    [PlanningFact]
    public async Task TheStorageCheckFindsOnlyFilesThatNoEmailNames()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled);
        var ana = app.User();
        await ana.Mailbox(manage: false);
        await ana.Do(service =>
            service.CreateDraft(
                new(
                    Email: new("Here.", "Files", ["lee@example.test"], Attachments: [new("a.txt", Text: "a")])
                ),
                default
            )
        );
        var kept = Assert.Single(await app.Store.List("messages/", default));
        await app.Store.Put($"messages/{ana.Id:N}/{Guid.NewGuid():N}", new byte[] { 1, 2, 3 }, null, default);
        Task<T> Area<T>(Func<IStorageArea, Task<T>> act) =>
            app.Machine<IEnumerable<IStorageArea>, T>(areas =>
                act(areas.Single(area => area.Name == "messages"))
            );
        // It could belong to an email that is being saved at this moment.
        Assert.Equal((2, 0), Of(await Area(area => area.Report(default))));
        Assert.Equal(0, await Area(area => area.Sweep(default)));
        app.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal((2, 1), Of(await Area(area => area.Report(default))));
        Assert.Equal(1, await Area(area => area.Sweep(default)));
        Assert.Equal(kept.Key, Assert.Single(await app.Store.List("messages/", default)).Key);

        static (int, int) Of(StorageAreaReport report) => (report.Objects, report.Unreferenced);
    }

    [PlanningFact]
    public async Task ARemovedAccountLeavesNothingOfItsMail()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled);
        var (ana, ben) = (app.User(), app.User());
        foreach (var (owner, address) in new[] { (ana, MessageOwner.Address), (ben, "ben@example.test") })
        {
            var mailbox = await owner.Mailbox(address, manage: false);
            mailbox.Receives(Lee, "Plan", "On Friday?");
            await owner.SendEmail(new(["lee@example.test"], "Hello", "Hi."));
            await owner.Do(service =>
                service.CreateDraft(
                    new(
                        Email: new(
                            "Later",
                            "Idea",
                            ["lee@example.test"],
                            Attachments: [new("a.txt", Text: "a")]
                        )
                    ),
                    default
                )
            );
        }
        await app.Look();
        await app.As<IUserService, bool>(app.AdminId, service => service.Remove(ana.Id, default));
        Assert.Equal(
            [$"messages/{ben.Id:N}/"],
            (await app.Store.List("messages/", default)).Select(item => item.Key[..42]).Distinct()
        );
        await using var db = app.Db(ana.Id);
        Assert.Equal(0, await db.Messages.CountAsync());
        Assert.Equal(0, await db.Emails.CountAsync());
        Assert.Equal(0, await db.Mailboxes.CountAsync());
        Assert.Equal(0, await db.Conversations.CountAsync());
        Assert.Equal(0, await db.Participants.CountAsync());
        Assert.Equal(0, await db.Receipts.CountAsync());
        Assert.Equal(0, await db.Preferences.CountAsync());
        Assert.Equal(3, (await ben.Threads()).Total);
    }
}
