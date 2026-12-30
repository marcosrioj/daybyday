using System.Net;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Email;

// Earlier mail is copied when the user asks for it. It only adds to the history: nobody is told, nothing is read by OpenAI and
// nothing in the mailbox or the planner changes.
[Collection("planning")]
public sealed class MailboxImportTests(PlanningDatabase database)
{
    private const string Lee = "Lee Sample <lee@example.test>";
    private const string Max = "Max Sample <max@example.test>";

    private static Task<MessageHarness> Start(PlanningDatabase database) =>
        MessageHarness.Start(database, SmsModes.Disabled);

    private static Task<Guid> Import(MessageOwner owner, DateTimeOffset since, string? notice = null) =>
        owner.Email(service =>
            service.StartImport(owner.Account(), new(since, notice ?? MessageNotices.Keeping), default)
        );

    private static async Task<MailboxImportDto> Shown(MessageOwner owner) => (await owner.Shown()).Import!;

    // Runs the worker until the import is over, or until it has nothing to do for now.
    private static async Task<MailboxImportDto> Run(MessageHarness app, MessageOwner owner, int most = 30)
    {
        for (var step = 0; step < most; step++)
        {
            if ((await Shown(owner)).FinishedUtc != null)
            {
                break;
            }
            await app.Pass(TimeSpan.FromSeconds(5));
        }
        return await Shown(owner);
    }

    private static async Task Fails(Func<Task> act, string code, int status = 409)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(act);
        Assert.Equal((code, status), (error.Message, error.Status));
    }

    [PlanningFact]
    public async Task EarlierMailComesWithoutAnyEffect()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = app.Gmail.Mailbox(MessageOwner.Address);
        void Later(int days = 1) => app.Clock.Advance(TimeSpan.FromDays(days));

        // What was there long before the user let DayByDay save anything.
        var old = mailbox.Receives(Lee, "Too old", "Before the day that the user chose.");
        Later();
        var since = app.Clock.Now;
        Later();
        var question = mailbox.Receives(
            Lee,
            "Interview",
            "Friday at 3?",
            headers: ("Message-ID", "<ask@example.test>")
        );
        Later();
        var answer = mailbox.Writes(
            "lee@example.test, max@example.test",
            "Re: Interview",
            "Yes, that works.",
            question
        );
        var list = mailbox.Receives(
            "News <news@example.test>",
            "News",
            "Weekly.",
            headers: ("List-Id", "<news.example.test>")
        );
        mailbox.Receives(
            "Shop <shop@example.test>",
            "Sale",
            "Buy.",
            labels: ["INBOX", "CATEGORY_PROMOTIONS"]
        );
        mailbox.Receives("Spam <spam@example.test>", "Win", "Click.", labels: ["SPAM"]);
        mailbox.Receives(Max, "Old bill", "In Trash.", labels: ["TRASH"]);
        var begun = mailbox.AddDraft(
            new()
            {
                Text = "Unfinished.",
                Headers = [("From", MessageOwner.Address), ("To", "max@example.test"), ("Subject", "Idea")],
            },
            null
        );
        // The interview is in the planner already, with the email as its source.
        var visit = await app.As<ICalendarService, string>(ana.Id, service =>
            service.Create(
                new(
                    Guid.NewGuid().ToString("N"),
                    "Interview",
                    "",
                    MessageHarness.Zone,
                    StartUtc: app.Clock.Now.AddDays(3),
                    EndUtc: app.Clock.Now.AddDays(3).AddHours(1),
                    Provider: "gmail",
                    ExternalId: "ask@example.test"
                ),
                default
            )
        );
        Later();
        await ana.Mailbox();
        await ana.Sorts(MessageChannels.Email);
        app.Gmail.Forget();
        var labels = mailbox.Mails.ToDictionary(mail => mail.Id, mail => string.Join(' ', mail.Labels));

        await Import(ana, since);
        Assert.Equal(
            (ImportEntry.Waiting, ImportEntry.Messages),
            ((await Shown(ana)).State, (await Shown(ana)).Phase)
        );
        var result = await Run(app, ana);
        // Three messages and a draft were copied. The one of a shop is left out, as it is when it arrives.
        Assert.Equal(
            (ImportEntry.Done, 5, 4, 0, 1, 0, 1, 0, null),
            (
                result.State,
                result.Found,
                result.Saved,
                result.Known,
                result.Skipped,
                result.Missing,
                result.Linked,
                result.Failures,
                result.Error
            )
        );
        var thread = await ana.Thread(question);
        Assert.Equal(
            [
                ("Friday at 3?", MessageEntry.In, MessageStates.Received),
                ("Yes, that works.", MessageEntry.Out, MessageStates.Sent),
            ],
            thread.Messages.Select(message => (message.Text, message.Direction, message.State))
        );
        Assert.Equal(
            ["Lee Sample", "max@example.test"],
            thread.Thread.People.Select(person => person.Name).Order()
        );
        Assert.Equal(
            (0, false, "Interview"),
            (thread.Thread.Unread, thread.Thread.NeedsReview, thread.Thread.Title)
        );
        // The conversation leads to the event that was made from it, and nothing was added.
        Assert.Equal(visit, Assert.Single(thread.Thread.Links).ItemId);
        Assert.Single(await ana.Events("Interview"));
        var step = thread.Messages[0].Outcomes.Single(item => item.Stage == MessageStages.Intake);
        Assert.Equal((MessageResults.Skipped, "earlier"), (step.Status, step.Reason));
        Assert.NotNull(await ana.Message(list));
        Assert.Null(await ana.Message(old));
        var draft = Assert.Single((await ana.Do(service => service.Drafts(new(), default))).Items);
        Assert.Equal(("Idea", "Unfinished."), (draft.Subject, draft.Text));
        Assert.Equal(question.Time, thread.Messages[0].CreatedUtc, TimeSpan.FromSeconds(1));

        Assert.Empty(app.OpenAi.Prompts);
        Assert.Empty(await ana.Bell());
        Assert.Equal(0, (await ana.Messages()).Unread);
        Assert.DoesNotContain(app.Gmail.Calls, call => !call.StartsWith("GET ", StringComparison.Ordinal));
        Assert.Equal(
            labels,
            mailbox.Mails.ToDictionary(mail => mail.Id, mail => string.Join(' ', mail.Labels))
        );
        Assert.Contains(begun, mailbox.Drafts.Keys);
        var actions = await ana.Actions();
        Assert.Equal(
            ["messages_import_done", "messages_import_start"],
            actions.Where(action => action.Contains("import"))
        );

        // A second one finds everything and adds nothing.
        await Import(ana, since);
        result = await Run(app, ana);
        Assert.Equal(
            (ImportEntry.Done, 5, 0, 4, 1, 0),
            (result.State, result.Found, result.Saved, result.Known, result.Skipped, result.Linked)
        );
        Assert.Equal(3, (await ana.Threads()).Total);
    }

    // The list is long. A failure, another process and a cut in the middle cost nothing and repeat nothing.
    [PlanningFact]
    public async Task AnImportGoesOnWhereItStopped()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = app.Gmail.Mailbox(MessageOwner.Address);
        var since = app.Clock.Now;
        for (var index = 0; index < 120; index++)
        {
            app.Clock.Advance(TimeSpan.FromMinutes(1));
            mailbox.Receives(Lee, $"Earlier {index}", $"Text {index}");
        }
        await ana.Mailbox();
        await Import(ana, since);
        await app.Pass(TimeSpan.FromSeconds(5));
        var part = await Shown(ana);
        Assert.Equal((ImportEntry.Running, 50, 50), (part.State, part.Found, part.Saved));

        app.Gmail.Refuse("GET /messages", HttpStatusCode.TooManyRequests);
        await app.Pass(TimeSpan.FromSeconds(5));
        part = await Shown(ana);
        Assert.Equal(
            (ImportEntry.Running, 50, 1, "email_busy"),
            (part.State, part.Saved, part.Failures, part.Error)
        );

        // One of the messages disappears between the list and the reading of it.
        var gone = mailbox.Mails[10];
        app.Gmail.During = call =>
        {
            if (call == $"GET /messages/{gone.Id}" && mailbox.Find(gone.Id) != null)
            {
                mailbox.Delete(gone);
            }
            return Task.CompletedTask;
        };
        // The process stopped while it held the import. Another one takes it over when the claim ends.
        await app.Database.Maintain(
            $"update messages.imports set state = 'running', next_utc = '{app.Clock.Now.AddMinutes(5):O}';"
        );
        await using var other = app.Another();
        await other.Tick();
        Assert.Equal(50, (await Shown(ana)).Saved);
        await other.Pass(TimeSpan.FromMinutes(5));
        var result = await Run(other, ana);
        Assert.Equal(
            (ImportEntry.Done, 120, 119, 1, 0, null),
            (result.State, result.Found, result.Saved, result.Missing, result.Failures, result.Error)
        );
        Assert.Equal(119, (await ana.Threads()).Total);
        Assert.Equal(119, (await ana.Shown()).Messages);
    }

    // What arrives from the moment on that the user let DayByDay save mail is new, whatever the import does meanwhile.
    [PlanningFact]
    public async Task MailThatArrivesMeanwhileIsNewMail()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = app.Gmail.Mailbox(MessageOwner.Address);
        var since = app.Clock.Now;
        var earlier = mailbox.Receives(Lee, "Earlier", "One");
        app.Clock.Advance(TimeSpan.FromDays(1));
        await ana.Mailbox();
        // Nobody looked since this one came.
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var before = mailbox.Receives(Lee, "A moment before", "Two");
        await Import(ana, since);
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var after = mailbox.Receives(Max, "A moment after", "Three");
        var answer = mailbox.Receives(Lee, "Re: Earlier", "Four", earlier);
        var result = await Run(app, ana);
        await app.Look();
        Assert.Equal((ImportEntry.Done, 1), (result.State, result.Saved));
        foreach (
            var (mail, unread, reason) in new[]
            {
                (before, 1, null),
                (after, 1, null),
                (answer, 1, null),
                (earlier, 1, "earlier"),
            }
        )
        {
            var message = (await ana.Message(mail))!;
            Assert.Equal(reason, message.Outcomes.Single(step => step.Stage == MessageStages.Intake).Reason);
            Assert.Equal(unread, (await ana.Thread(mail)).Thread.Unread);
        }
        Assert.Equal(3, (await ana.Messages()).Unread);
        Assert.Equal(["One", "Four"], (await ana.Thread(earlier)).Messages.Select(message => message.Text));
    }

    [PlanningFact]
    public async Task AnImportCanBeStopped()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = app.Gmail.Mailbox(MessageOwner.Address);
        var since = app.Clock.Now;
        for (var index = 0; index < 60; index++)
        {
            app.Clock.Advance(TimeSpan.FromMinutes(1));
            mailbox.Receives(Lee, $"Earlier {index}", $"Text {index}");
        }
        await ana.Mailbox();
        await Import(ana, since);
        await Fails(() => Import(ana, since), "email_import_running");
        await app.Pass(TimeSpan.FromSeconds(5));
        // The user stops it while a page is read. That page adds nothing any more.
        app.Gmail.During = async call =>
        {
            if (call == "GET /messages")
            {
                app.Gmail.During = null;
                Assert.True(await ana.Email(service => service.CancelImport(ana.Account(), default)));
            }
        };
        await app.Pass(TimeSpan.FromSeconds(5));
        var stopped = await Shown(ana);
        Assert.Equal((ImportEntry.Cancelled, 50), (stopped.State, stopped.Saved));
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Equal(50, (await ana.Threads()).Total);
        await Fails(
            () => ana.Email(service => service.CancelImport(ana.Account(), default)),
            "email_import_missing",
            404
        );

        await Import(ana, since);
        var result = await Run(app, ana);
        Assert.Equal((ImportEntry.Done, 10, 50), (result.State, result.Saved, result.Known));

        // Whoever takes the agreement back stops it as well.
        await Import(ana, since);
        await ana.Keep(on: false);
        Assert.Equal(ImportEntry.Cancelled, (await Shown(ana)).State);
        Assert.Equal(60, (await ana.Threads()).Total);
    }

    [PlanningFact]
    public async Task AnImportWaitsForItsOwnAccount()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = app.Gmail.Mailbox(MessageOwner.Address);
        var since = app.Clock.Now;
        mailbox.Receives(Lee, "Earlier", "One");
        app.Clock.Advance(TimeSpan.FromDays(1));
        await ana.Mailbox();
        await Import(ana, since);
        app.Connections.Disconnect(ana.Id, "google");
        for (var hour = 0; hour < 30; hour++)
        {
            await app.Pass(TimeSpan.FromHours(1));
        }
        var waits = await Shown(ana);
        Assert.Equal((0, null), (waits.Failures, waits.FinishedUtc));
        // Another account of the same service has nothing to do with it.
        var other = await ana.Mailbox("other@example.test", keep: false);
        other.Receives(Max, "Other", "Not hers to copy.");
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Empty((await ana.Threads()).Items);
        app.Connections.Connect(ana.Id, "google", MessageOwner.Address, true, mailbox.Token);
        await app.Pass(TimeSpan.FromMinutes(20));
        await app.Pass(TimeSpan.FromMinutes(20));
        var result = await Run(app, ana);
        Assert.Equal((ImportEntry.Done, 1), (result.State, result.Saved));
        Assert.Equal("Earlier", Assert.Single((await ana.Threads()).Items).Title);
    }

    [PlanningFact]
    public async Task AnImportNeedsAnAgreementOfItsOwn()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);
        var ana = app.User();
        await ana.Mailbox(keep: false);
        var since = app.Clock.Now.AddDays(-30);
        await Fails(() => Import(ana, since), "email_not_kept");
        await ana.Keep();
        await Fails(() => Import(ana, since, "2020-01-01"), "message_notice_changed");
        await Fails(() => Import(ana, app.Clock.Now.AddDays(1)), "invalid_message", 422);
        await Fails(() => Import(ana, new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero)), "invalid_message", 422);
        await Fails(
            () =>
                ana.Email(service =>
                    service.StartImport(Guid.NewGuid(), new(since, MessageNotices.Keeping), default)
                ),
            "message_account_missing",
            404
        );
        var bob = app.User();
        await Fails(
            () =>
                bob.Email(service =>
                    service.StartImport(ana.Account(), new(since, MessageNotices.Keeping), default)
                ),
            "message_account_missing",
            404
        );
        Assert.Null((await ana.Shown()).Import);
    }

    // Without the permission to change the mailbox its drafts stay there, because nobody could keep the copy up to date.
    [PlanningFact]
    public async Task DraftsComeOnlyWithThePermissionToChangeThem()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = app.Gmail.Mailbox(MessageOwner.Address);
        var since = app.Clock.Now.AddDays(-1);
        mailbox.AddDraft(
            new() { Text = "Unfinished.", Headers = [("From", MessageOwner.Address), ("Subject", "Idea")] },
            null
        );
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await ana.Mailbox(manage: false);
        await Import(ana, since);
        var result = await Run(app, ana);
        Assert.Equal((ImportEntry.Done, 0, 0), (result.State, result.Found, result.Saved));
        Assert.Empty((await ana.Threads()).Items);
    }

    // ---- taking the copies back ----

    [PlanningFact]
    public async Task TheCopiesOfAMailboxCanBeDeletedAndTheMailboxStaysAsItIs()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(Lee, "Plan", "One");
        await app.Look();
        await ana.SendEmail(new(["max@example.test"], "Hello", "Hi"));
        var visit = await ana.Event("Visit", app.Clock.Now.AddDays(2));
        await ana.Remind(ConversationEntry.Event, visit, channel: MessageChannels.Email);
        app.Gmail.Refuse("POST /upload/messages/send", HttpStatusCode.TooManyRequests);
        await ana.SendEmail(new(["max@example.test"], "Waits", "Hi", Attachments: [new("a.txt", Text: "a")]));
        var count = mailbox.Mails.Count;
        app.Gmail.Forget();

        Assert.True(await ana.Email(service => service.Clear(ana.Account(), default)));
        Assert.Empty((await ana.Threads()).Items);
        var shown = await ana.Shown();
        Assert.Equal((null, 0, null), (shown.KeptUtc, shown.Messages, shown.Import));
        Assert.Empty(await app.Store.List($"messages/{ana.Id:N}/", default));
        // The message that waited is not sent any more, and new mail stays where it is.
        mailbox.Receives(Lee, "Later", "Two");
        await app.Pass(TimeSpan.FromMinutes(10));
        Assert.Empty((await ana.Threads()).Items);
        Assert.Equal(count + 1, mailbox.Mails.Count);
        Assert.DoesNotContain(mailbox.Sent, item => item.Subject == "Waits");
        Assert.DoesNotContain("TRASH", mail.Labels);
        await using (var db = app.Db(ana.Id))
        {
            Assert.All(await db.Participants.ToArrayAsync(), person =>
                Assert.Equal(("", ""), (person.Name, person.Address))
            );
            Assert.Single(await db.Reminders.ToArrayAsync());
        }

        // Without the account nothing of it is left.
        app.Connections.Disconnect(ana.Id, "google");
        Assert.True(await ana.Email(service => service.Clear(ana.Account(), default)));
        await using (var db = app.Db(ana.Id))
        {
            Assert.Empty(await db.Mailboxes.ToArrayAsync());
            Assert.Empty(await db.Reminders.ToArrayAsync());
        }
        await Fails(
            () => ana.Email(service => service.Clear(ana.Account(), default)),
            "message_account_missing",
            404
        );
    }
}
