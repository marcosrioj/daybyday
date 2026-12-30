using System.Net;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Email;

// Reading a mailbox: what the user agrees to first, what is saved of a message and what is left out, and that nothing is lost
// or saved twice. OpenAI is off in all of them, because saving mail never needs it.
[Collection("planning")]
public sealed class EmailCaptureTests(PlanningDatabase database)
{
    private const string Sam = "Sam Guest <sam@example.test>";
    private const string Lee = "Lee Example <lee@example.test>";

    // What a user sees of a message: where it came from, and each step with its result.
    private static string[] Steps(MessageDto message) =>
        [
            .. message.Outcomes.Select(step =>
                $"{step.Stage} {step.Status}{(step.Reason == null ? "" : $" ({step.Reason})")}"
            ),
        ];

    // ---- what the user agrees to ----

    [PlanningFact]
    public async Task NothingOfAMailboxIsReadBeforeTheUserAgrees()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox(keep: false);
        var before = mailbox.Receives(Sam, "Before", "Nobody may read this.");
        await app.Look();
        Assert.Empty(app.Gmail.Calls);
        var shown = await ana.Shown();
        Assert.Equal(
            (true, null, null, 0, null),
            (shown.Connected, shown.KeptUtc, shown.CheckedUtc, shown.Messages, shown.Error)
        );

        // The words that they agree to are the ones that the page shows now.
        foreach (var notice in new[] { null, "2020-01-01" })
        {
            await MessageHarness.Refused("message_notice_changed", 409, () =>
                ana.Email(service => service.Keep(ana.Account(), new(true, notice), default))
            );
        }
        Assert.Equal(MessageNotices.Keeping, (await ana.Messages()).KeepingNotice);

        // From then on every new message is here. What the mailbox held before stays there.
        await ana.Keep();
        await app.Tick();
        var mail = mailbox.Receives(Sam, "Friday", "Could we move Friday's visit to 3 p.m.?");
        await app.Look();
        Assert.Null(await ana.Taken(before));
        Assert.Equal((1, 1), ((await ana.Shown()).Messages, (await ana.Messages()).Unread));

        // Without the agreement nothing more is read. What is here stays until the user deletes it.
        await ana.Keep(on: false);
        app.Gmail.Forget();
        var after = mailbox.Receives(Sam, "Saturday", "And this one stays there.");
        await app.Look();
        Assert.Empty(app.Gmail.Calls);
        Assert.Null(await ana.Taken(after));
        Assert.Equal("Friday", (await ana.Thread(mail)).Thread.Title);
    }

    // Everybody has mail, and nobody needs a phone, a service number or OpenAI for it.
    [PlanningFact]
    public async Task AMessageIsHereWithItsConversationAndWhatHappenedToIt()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled);
        app.OpenAi.Current = new(
            new(false, "openai_unconfigured", null, null),
            new(false, "openai_unconfigured", null, null)
        );
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(
            Sam,
            "Friday",
            "Could we move Friday's visit to 3 p.m.?\n\nOn Sun, Ana wrote:\n> See you on Friday.",
            files: [FakeFile.Of("map.txt", "north")],
            cc: Lee
        );
        await app.Look();

        var thread = await ana.Thread(mail);
        Assert.Equal(
            (MessageChannels.Email, "guest", "Friday", "Sam Guest", 1, false, "open"),
            (
                thread.Thread.Channel,
                thread.Thread.Kind,
                thread.Thread.Title,
                thread.Thread.Participant,
                thread.Thread.Unread,
                thread.Thread.NeedsReview,
                thread.Thread.State
            )
        );
        Assert.Equal(
            (ana.Account(), "google", MessageOwner.Address, MessageOwner.Address),
            (
                thread.Thread.Account!.Id,
                thread.Thread.Account.Provider,
                thread.Thread.Account.Label,
                thread.Thread.Account.Sender
            )
        );
        // Whoever only gets a copy is no person of the conversation until they write.
        Assert.Equal("Sam Guest", Assert.Single(thread.Thread.People).Name);

        var message = Assert.Single(thread.Messages);
        Assert.Equal(
            ("in", "Sam Guest", "Could we move Friday's visit to 3 p.m.?", MessageStates.Received, "mailbox"),
            (message.Direction, message.Participant, message.Text, message.State, message.Source)
        );
        Assert.Equal(["intake saved", "reply filed", "sorting skipped (sorting_off)"], Steps(message));
        Assert.Null(message.Effect);
        var email = message.Email!;
        Assert.Equal(
            ("Friday", Sam, EmailEntry.Person, true, true, false, true, mail.Id),
            (
                email.Subject,
                email.From,
                email.Nature,
                email.Verified,
                email.Kept,
                email.Seen,
                email.Inbox,
                email.RemoteId
            )
        );
        Assert.Equal([MessageOwner.Address], email.To);
        Assert.Equal(["lee@example.test"], email.Cc);
        Assert.Contains("See you on Friday.", email.Quoted);
        Assert.Equal(("map.txt", 5), (email.Files[0].FileName, email.Files[0].Size));
        Assert.Equal(("gmail", mail.Header("Message-ID")!.Trim('<', '>')), Origin(message));

        // Nobody asked OpenAI, nothing was added to the planner, and the bell is silent.
        Assert.Empty(app.OpenAi.Prompts);
        Assert.Empty(await ana.Do(service => service.Notifications(default)));
        Assert.All((await app.Activity(ana.Id)).Items, item => Assert.Equal("web", item.Source));
    }

    private static (string, string) Origin(MessageDto message) =>
        (message.Origin!.Provider, message.Origin.ExternalId);

    // An account from before encryption has no key until the user makes one. Until then the mailbox waits as it is.
    [PlanningFact]
    public async Task WithoutAKeyNothingIsReadAndNothingIsLost()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User(encrypted: false);
        await MessageHarness.Refused("messages_key_required", 409, () => ana.Mailbox());

        // Somebody whose mail was read before encryption came. The position is from then.
        await using (var db = app.Db(ana.Id))
        {
            db.Mailboxes.Add(
                new()
                {
                    Id = ana.Account(),
                    UserId = ana.Id,
                    Provider = "google",
                    Address = MessageOwner.Address,
                    KeptUtc = app.Clock.Now,
                    KeptNotice = MessageNotices.Keeping,
                    Position = "{\"Start\":1000}",
                    CheckUtc = app.Clock.Now,
                    Version = 1,
                    CreatedUtc = app.Clock.Now,
                    UpdatedUtc = app.Clock.Now,
                }
            );
            await db.SaveChangesAsync();
        }
        var mailbox = app.Gmail.Mailbox(MessageOwner.Address);
        var mail = mailbox.Receives(Sam, "Friday", "It waits for the key.");
        await app.Tick();
        Assert.Equal("messages_key_required", (await ana.Shown()).Error);
        Assert.Null(await ana.Taken(mail));

        await ana.NewKey();
        await app.Pass(TimeSpan.FromMinutes(15));
        Assert.Null((await ana.Shown()).Error);
        Assert.Equal("It waits for the key.", (await ana.Message(mail))!.Text);
    }

    // ---- what is left out ----

    [PlanningFact]
    public async Task WhatNobodyWroteToTheUserStaysInTheMailbox()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var blocked = mailbox.Receives(Lee, "Hello", "Do you remember me?");
        await app.Look();
        var lee = (await ana.Thread(blocked)).Thread.ParticipantId!.Value;
        await ana.Do(service => service.BlockParticipant(lee, new(true), default));

        (FakeMail Mail, string? Outcome)[] left =
        [
            (mailbox.Receives(Sam, "Prize", "You won.", labels: ["SPAM", "UNREAD"]), null),
            (mailbox.Receives(Sam, "Old", "Gone already.", labels: ["TRASH"]), null),
            (
                mailbox.Receives(Sam, "Sale", "Half price.", labels: ["CATEGORY_PROMOTIONS", "INBOX"]),
                "category"
            ),
            (mailbox.Receives(Sam, "Party", "Photos.", labels: ["CATEGORY_SOCIAL", "INBOX"]), "category"),
            (mailbox.Receives(Sam, "Digest", "Posts.", labels: ["CATEGORY_FORUMS", "INBOX"]), "category"),
            (mailbox.Receives(Sam, "Filed", "A filter moved it.", labels: ["Label_1"]), "not_in_inbox"),
            (mailbox.Receives($"Ana <{MessageOwner.Address}>", "Note", "Is this me?"), "own_address"),
            (mailbox.Receives(Lee, "Again", "Still here."), "blocked"),
        ];
        var here = mailbox.Receives(Sam, "Lunch", "Updates are fine.", labels: ["CATEGORY_UPDATES", "INBOX"]);
        await app.Look();
        foreach (var (mail, outcome) in left)
        {
            Assert.Equal(outcome, await ana.Taken(mail));
            Assert.Null(await ana.Message(mail));
        }
        Assert.Equal("Lunch", (await ana.Thread(here)).Thread.Title);
        var shown = await ana.Shown();
        Assert.Equal((7, 7, 2), (shown.Checked, shown.Skipped, shown.Messages));

        // Somebody takes one out of Spam, and then it arrives like any other.
        mailbox.Change(left[0].Mail, ["INBOX"], ["SPAM"]);
        await app.Look();
        Assert.Equal("You won.", (await ana.Message(left[0].Mail))!.Text);

        // An answer belongs to its conversation wherever a filter puts it.
        var answer = mailbox.Receives(Sam, "Re: Lunch", "At noon?", here, labels: ["Label_1"]);
        await app.Look();
        Assert.Equal(
            ["Updates are fine.", "At noon?"],
            (await ana.Thread(answer)).Messages.Select(row => row.Text)
        );
    }

    // What a system sends is there to read. It joins no list of people, makes no conversation new and asks for nothing.
    [PlanningTheory]
    [InlineData(EmailEntry.Automatic, "Auto-Submitted", "auto-generated; type=report")]
    [InlineData(EmailEntry.Away, "Auto-Submitted", "auto-replied (vacation)")]
    [InlineData(EmailEntry.Away, "X-Autoreply", "yes")]
    [InlineData(EmailEntry.Calendar, "Sender", "Google Calendar <calendar-notification@google.com>")]
    [InlineData(EmailEntry.List, "List-Id", "<news.example.test>")]
    [InlineData(EmailEntry.Person, "Auto-Submitted", "no")]
    public async Task MailOfASystemIsOnlyThereToRead(string nature, string header, string value)
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(Sam, "Report", "Everything is fine.", headers: [(header, value)]);
        await app.Look();
        var thread = await ana.Thread(mail);
        var message = Assert.Single(thread.Messages);
        Assert.Equal((nature, "Everything is fine."), (message.Email!.Nature, message.Text));
        if (nature == EmailEntry.Person)
        {
            Assert.Equal((1, "Sam Guest"), (thread.Thread.Unread, thread.Thread.Participant));
            return;
        }
        Assert.Equal([$"intake skipped ({nature})"], Steps(message));
        Assert.Equal(
            (0, false, null),
            (thread.Thread.Unread, thread.Thread.NeedsReview, thread.Thread.ParticipantId)
        );
        Assert.Equal(("Report", "Sam Guest"), (thread.Thread.Title, thread.Thread.Participant));
        Assert.Equal(nature, await ana.Taken(mail));
    }

    // ---- once, and in the right place ----

    [PlanningFact]
    public async Task AConversationHoldsWhatEverybodyWroteWhereverTheyWroteIt()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var first = mailbox.Receives(Sam, "Lunch", "On Friday?");
        await app.Look();
        // The user answers with another program.
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var answer = mailbox.Writes("sam@example.test", "Re: Lunch", "Friday is fine.", first);
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var next = mailbox.Receives(Sam, "Re: Lunch", "At noon then.", answer);
        await app.Look();

        var thread = await ana.Thread(first);
        Assert.Equal(1, (await ana.Threads()).Total);
        Assert.Equal(
            [("in", "On Friday?"), ("out", "Friday is fine."), ("in", "At noon then.")],
            thread.Messages.Select(message => (message.Direction, message.Text))
        );
        Assert.Equal((2, "At noon then."), (thread.Thread.Unread, thread.Thread.LastText));
        Assert.Equal(
            ("answer", "written_elsewhere", "answer"),
            (await ana.Taken(first), await ana.Taken(answer), await ana.Taken(next))
        );
        Assert.Equal(MessageStates.Sent, thread.Messages[1].State);

        // The same subject and the same person are not enough. The mailbox says what belongs together.
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var other = mailbox.Receives(Sam, "Lunch", "Another one.");
        await app.Look();
        Assert.NotEqual(thread.Thread.Id, (await ana.Thread(other)).Thread.Id);
        Assert.Equal(2, (await ana.Threads()).Total);
        // One that they begin with another program is here as well.
        var begun = mailbox.Writes("Lee Example <lee@example.test>", "Garden", "Shall we plant the tree?");
        await app.Look();
        Assert.Equal(("Garden", "Lee Example", 0), await Shown(ana, begun));
    }

    private static async Task<(string?, string?, int)> Shown(MessageOwner owner, FakeMail mail)
    {
        var thread = (await owner.Thread(mail)).Thread;
        return (thread.Title, thread.Participant, thread.Unread);
    }

    // The mailbox says it twice, two notices come at once, and two workers look at the same moment.
    [PlanningFact]
    public async Task AMessageIsSavedOnce()
    {
        await using var app = await MessageHarness.Start(database);
        app.Watch();
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(Sam, "Lunch", "On Friday?");
        await app.Notice(FakePubSub.Notice(MessageOwner.Address), app.PubSub.Token());
        await app.Notice(FakePubSub.Notice(MessageOwner.Address), app.PubSub.Token());
        await using var other = app.Another();
        await Task.WhenAll(app.Tick(), other.Tick());
        await app.Tick();
        // The service tells the same part of its record again.
        await using (var db = app.Db(ana.Id))
        {
            await db.Mailboxes.ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.Position, "{\"Start\":1000}")
            );
        }
        await app.Notice();
        await app.Look();
        Assert.Equal("answer", await ana.Taken(mail));
        Assert.Single((await ana.Thread(mail)).Messages);
        Assert.Equal((1, 1), ((await ana.Shown()).Messages, app.Gmail.Count($"GET /messages/{mail.Id}")));
    }

    // Labels and deletions are the mailbox's own. The conversation here follows them and keeps its words.
    [PlanningFact]
    public async Task WhatTheMailboxSaysAboutAMessageIsShownHere()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(Sam, "Lunch", "On Friday?");
        await app.Look();
        async Task<(bool Seen, bool Starred, bool Inbox, bool Trashed, bool Missing)> Flags()
        {
            var email = (await ana.Message(mail))!.Email!;
            return (email.Seen, email.Starred, email.Inbox, email.Trashed, email.Missing);
        }
        Assert.Equal((false, false, true, false, false), await Flags());
        mailbox.Change(mail, ["STARRED"], ["UNREAD"]);
        await app.Look();
        Assert.Equal((true, true, true, false, false), await Flags());
        // Reading it in the mailbox does not read it here.
        Assert.Equal(1, (await ana.Thread(mail)).Thread.Unread);
        mailbox.Change(mail, ["TRASH"], ["INBOX"]);
        await app.Look();
        Assert.Equal((true, true, false, true, false), await Flags());
        mailbox.Delete(mail);
        await app.Look();
        Assert.True((await Flags()).Missing);
        Assert.Equal("On Friday?", (await ana.Message(mail))!.Text);
    }

    // A server gives a message back. The user sees it at the message that did not arrive. While the server still tries, nothing
    // failed yet, so nobody should send it again.
    [PlanningFact]
    public async Task AMessageThatCameBackAsksForALook()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        await ana.SendEmail(new(["nobody@example.test"], "Hello", "Are you there?"));
        await app.Look();
        var sent = Assert.Single(mailbox.Sent);
        Assert.Equal(MessageStates.Sent, (await ana.Message(sent))!.State);
        mailbox.Receives(
            "Mail Delivery Subsystem <mailer-daemon@example.test>",
            "Delivery Status Notification (Delay)",
            "It will be tried for 46 more hours.",
            sent,
            headers: ("Auto-Submitted", "auto-replied")
        );
        await app.Look();
        var waits = await ana.Thread(sent);
        Assert.Equal((false, 1), (waits.Thread.NeedsReview, waits.Thread.Unread));
        Assert.Equal(
            [(MessageStates.Sent, "delayed", false), (MessageStates.Received, "delayed", false)],
            waits.Messages.Select(message => (message.State, message.Reason, message.NeedsReview))
        );

        mailbox.Receives(
            "Mail Delivery Subsystem <mailer-daemon@example.test>",
            "Delivery Status Notification (Failure)",
            "The address was not found.",
            sent,
            headers: [("Auto-Submitted", "auto-replied"), ("X-Failed-Recipients", "nobody@example.test")]
        );
        await app.Look();
        var thread = await ana.Thread(sent);
        Assert.True(thread.Thread.NeedsReview);
        Assert.Equal(
            [
                (MessageStates.Failed, "bounce", true),
                (MessageStates.Received, "delayed", false),
                (MessageStates.Received, "bounce", true),
            ],
            thread.Messages.Select(message => (message.State, message.Reason, message.NeedsReview))
        );
    }

    // ---- notices of new mail ----

    [PlanningFact]
    public async Task OnlyASignedNoticeForThisInstallationStartsALook()
    {
        await using var app = await MessageHarness.Start(database);
        app.Watch();
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        Assert.Equal(
            (FakePubSub.Topic, app.Clock.Now.AddDays(7).Date),
            (mailbox.Topic, mailbox.WatchedUntil!.Value.Date)
        );
        Assert.Equal(
            mailbox.WatchedUntil.Value,
            (await ana.Shown()).WatchedUntilUtc!.Value,
            TimeSpan.FromSeconds(1)
        );
        mailbox.Receives(Sam, "Lunch", "On Friday?");
        app.Gmail.Forget();
        var good = FakePubSub.Notice(MessageOwner.Address);
        string?[] rejected =
        [
            null,
            "Basic abc",
            app.PubSub.Token(audience: "https://other.example.test/api/mail/push"),
            app.PubSub.Token(email: "other@sample-project.iam.gserviceaccount.com"),
            app.PubSub.Token(verified: false),
            app.PubSub.Token(minutes: -2),
            app.PubSub.Token(issuer: "https://issuer.example.test"),
            app.PubSub.Token()[..^4] + "AAAA",
        ];
        foreach (var authorization in rejected)
        {
            await MessageHarness.Refused("access_denied", 401, () => app.Notice(good, authorization));
        }
        await MessageHarness.Refused("invalid_origin", 403, () =>
            app.Notice(
                FakePubSub.Notice(MessageOwner.Address, "projects/sample-project/subscriptions/other"),
                app.PubSub.Token()
            )
        );
        // One that nobody can read, or that names a mailbox of nobody, is taken and changes nothing.
        Assert.True(
            await app.Notice(new(new("not base64 json"), FakePubSub.Subscription), app.PubSub.Token())
        );
        Assert.True(await app.Notice(FakePubSub.Notice("someone@example.test"), app.PubSub.Token()));
        await app.Tick();
        Assert.Empty(app.Gmail.Calls);
        Assert.Equal(1, app.PubSub.Asked);

        await app.Notice();
        Assert.Equal(1, (await ana.Shown()).Messages);
    }

    // The notices end after a week. They are renewed before that, and the regular look goes on in any case.
    [PlanningFact]
    public async Task TheNoticesAreRenewedInTimeAndEndWithTheAgreement()
    {
        await using var app = await MessageHarness.Start(database);
        app.Watch();
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        Assert.Equal(1, app.Gmail.Count("POST /watch"));
        await app.Pass(TimeSpan.FromDays(3));
        Assert.Equal(1, app.Gmail.Count("POST /watch"));
        app.Gmail.Refuse("POST /watch", HttpStatusCode.ServiceUnavailable);
        await app.Pass(TimeSpan.FromDays(2));
        Assert.Equal((2, null), (app.Gmail.Count("POST /watch"), (await ana.Shown()).Error));
        await app.Look();
        Assert.Equal(3, app.Gmail.Count("POST /watch"));
        Assert.True((await ana.Shown()).WatchedUntilUtc > app.Clock.Now.AddDays(6));

        await ana.Keep(on: false);
        await app.Tick();
        Assert.Equal((1, null), (app.Gmail.Count("POST /stop"), mailbox.WatchedUntil));
        Assert.Null((await ana.Shown()).WatchedUntilUtc);
    }

    // ---- much mail, and what goes wrong ----

    [PlanningFact]
    public async Task ALongListIsReadPartByPartAndNothingIsLost()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        const int many = 620;
        for (var number = 0; number < many; number++)
        {
            mailbox.Receives($"Person {number} <p{number}@example.test>", $"Subject {number}", "Hello");
        }
        for (var run = 0; run < 16 && (await ana.Shown()).Messages < many; run++)
        {
            await app.Pass(TimeSpan.FromMinutes(5));
        }
        Assert.Equal(many, (await ana.Shown()).Messages);
        Assert.Equal((many, true), ((await ana.Threads()).Total, (await ana.Threads()).HasMore));
        // Each part of the record was read once.
        Assert.InRange(app.Gmail.Count("GET /messages/"), many, many);
    }

    // The service can answer with pages that hold nothing, and it forgets the name of a page soon. Then the page is found again
    // from the last change that was read, and nothing is passed over.
    [PlanningFact]
    public async Task APageOfTheRecordThatIsGoneIsFoundAgain()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(Sam, "Lunch", "On Friday?");
        mailbox.EmptyPages = 5;
        app.Gmail.Forget();
        await app.Pass(TimeSpan.FromMinutes(2));
        Assert.Equal((5, null), (app.Gmail.Count("GET /history"), await ana.Taken(mail)));
        mailbox.ForgetsPages = true;
        // The next look comes at once, because this one did not reach the end.
        await app.Tick();
        Assert.Equal((7, "answer"), (app.Gmail.Count("GET /history"), await ana.Taken(mail)));
        Assert.Equal(0, app.Gmail.Count("GET /profile"));
        Assert.Equal((null, null, 1), await Works(ana));
    }

    // Two processes run while a new version starts. The mailbox of one user is read by one of them at a time, and the mail of
    // another user does not wait for it.
    [PlanningFact]
    public async Task OneMailboxIsReadByOneWorkerAtATime()
    {
        await using var app = await MessageHarness.Start(database);
        await using var other = app.Another();
        var ana = app.User();
        var ben = app.User();
        var mine = (await ana.Mailbox()).Receives(Sam, "Lunch", "On Friday?");
        var theirs = (await ben.Mailbox("ben@example.test")).Receives(Sam, "Dinner", "On Monday?");
        var (reads, goes) = (new TaskCompletionSource(), new TaskCompletionSource());
        app.Gmail.During = async call =>
        {
            if (call == "GET /history" && reads.TrySetResult())
            {
                await goes.Task;
            }
        };
        app.Gmail.Forget();
        app.Clock.Advance(TimeSpan.FromMinutes(5));
        var slow = app.Tick();
        await reads.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await other.Tick();
        // One of the two mailboxes is held by the slow worker, and the other one is read, whichever of them does it.
        for (var wait = 0; wait < 300 && app.Gmail.Count("GET /history") < 2; wait++)
        {
            await Task.Delay(100);
        }
        Assert.Equal(2, app.Gmail.Count("GET /history"));
        goes.SetResult();
        await slow;
        await app.Tick();
        Assert.Equal(
            ("answer", "answer"),
            (await ana.Taken(mine), await ben.Taken(theirs, "ben@example.test"))
        );
        Assert.Equal((2, 2), (app.Gmail.Count("GET /history"), app.Gmail.Count("GET /messages/")));
    }

    // A restore, a new key and the end of an account wait for the look of that user, and nobody else waits for them.
    [PlanningFact]
    public async Task ALookEndsWhenItsUserIsRestored()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var ben = app.User();
        var mailbox = await ana.Mailbox();
        var mine = mailbox.Receives(Sam, "Lunch", "On Friday?");
        var (reads, goes) = (new TaskCompletionSource(), new TaskCompletionSource());
        app.Gmail.During = async call =>
        {
            if (call == "GET /history" && reads.TrySetResult())
            {
                await goes.Task;
            }
        };
        app.Clock.Advance(TimeSpan.FromMinutes(5));
        var look = app.Tick();
        await reads.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var restore = app.Machine<IUserWork, IDisposable>(work => work.Pause(ana.Id, default));
        await Task.Delay(200);
        Assert.False(restore.IsCompleted);
        goes.SetResult();
        using (await restore.WaitAsync(TimeSpan.FromSeconds(30)))
        {
            await look;
            // The look stopped where it was, and it does not begin again before the restore is over.
            Assert.Null(await ana.Taken(mine));
            var theirs = (await ben.Mailbox("ben@example.test")).Receives(Sam, "Dinner", "On Monday?");
            await app.Look();
            Assert.Equal(
                (null, "answer"),
                (await ana.Taken(mine), await ben.Taken(theirs, "ben@example.test"))
            );
        }
        await app.Look();
        Assert.Equal("answer", await ana.Taken(mine));
        Assert.Equal((null, null, 1), await Works(ana));
    }

    [PlanningFact]
    public async Task AFailureKeepsThePlaceAndTheNextLookFindsEverything()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(Sam, "Lunch", "On Friday?");
        foreach (
            var (fault, error) in new (Action, string)[]
            {
                (() => app.Gmail.Refuse("GET /history", HttpStatusCode.TooManyRequests), "email_busy"),
                (
                    () => app.Gmail.Refuse("GET /history", HttpStatusCode.InternalServerError),
                    "email_unavailable"
                ),
                (() => app.Gmail.Drop("GET /history"), "email_unavailable"),
                (() => mailbox.Revoked = true, "provider_reconnect"),
            }
        )
        {
            fault();
            await app.Pass(TimeSpan.FromMinutes(15));
            Assert.Equal(error, (await ana.Shown()).Error);
            Assert.Null(await ana.Taken(mail));
        }
        // The user connects the same account again.
        Assert.Equal("provider_reconnect", (await ana.Shown()).Problem);
        mailbox.Revoked = false;
        await app.Pass(TimeSpan.FromMinutes(15));
        Assert.Equal((null, null, 1), await Works(ana));

        // One message that cannot be read now waits, and keeps nothing else back.
        var slow = mailbox.Receives(Sam, "Slow", "I take a while.");
        var fast = mailbox.Receives(Lee, "Fast", "I do not.");
        app.Gmail.Refuse($"GET /messages/{slow.Id}", HttpStatusCode.ServiceUnavailable);
        await app.Look();
        Assert.Equal(("waiting", "answer"), (await ana.Taken(slow), await ana.Taken(fast)));
        await app.Look();
        Assert.Equal("answer", await ana.Taken(slow));
        // One that is deleted before it was read has nothing to show.
        var gone = mailbox.Receives(Sam, "Oops", "Wrong person.");
        mailbox.Delete(gone);
        await app.Look();
        Assert.Null(await ana.Message(gone));
    }

    private static async Task<(string?, string?, int)> Works(MessageOwner owner)
    {
        var shown = await owner.Shown();
        return (shown.Problem, shown.Error, shown.Messages);
    }

    // The service forgets its record after a week. What came meanwhile is read as earlier mail: it is here, and does nothing.
    [PlanningFact]
    public async Task AGapInTheRecordIsFilledWithoutAnyEffect()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        await ana.Sorts(MessageChannels.Email);
        var known = mailbox.Receives(Sam, "Before", "This one is known.");
        app.OpenAi.Outputs.Enqueue("{}");
        await app.Look();
        var asked = app.OpenAi.Prompts.Count;
        app.Clock.Advance(TimeSpan.FromDays(9));
        var missed = mailbox.Receives(Sam, "Meanwhile", "Nobody noticed me.");
        mailbox.ForgetHistory();
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await app.Tick();
        Assert.Equal("history_expired", (await ana.Shown()).Error);
        for (var page = 0; page < 6; page++)
        {
            await app.Look();
        }
        var shown = await ana.Shown();
        Assert.Equal((null, 2, "done"), (shown.Error, shown.Messages, shown.Import!.State));
        var thread = await ana.Thread(missed);
        Assert.Equal((0, false), (thread.Thread.Unread, thread.Thread.NeedsReview));
        Assert.Equal(["intake skipped (earlier)"], Steps(Assert.Single(thread.Messages)));
        Assert.Equal(asked, app.OpenAi.Prompts.Count);
        Assert.Equal(1, (await ana.Thread(known)).Thread.Unread);

        // New mail does what it always does.
        var next = mailbox.Receives(Sam, "After", "And me?");
        await app.Look();
        Assert.Equal(1, (await ana.Thread(next)).Thread.Unread);
        Assert.Equal(asked + 1, app.OpenAi.Prompts.Count);
    }

    // It forgets the rest of a part that was only half read. What waited in there is older than the last look.
    [PlanningFact]
    public async Task AGapInsideALongPartIsFilledFromItsBeginning()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var waiting = mailbox.Receives(Sam, "Meanwhile", "Nobody got to me.");
        mailbox.EmptyPages = 5;
        await app.Pass(TimeSpan.FromMinutes(10));
        Assert.Null(await ana.Taken(waiting));
        app.Clock.Advance(TimeSpan.FromDays(9));
        mailbox.ForgetHistory();
        await app.Tick();
        Assert.Equal("history_expired", (await ana.Shown()).Error);
        for (var page = 0; page < 6; page++)
        {
            await app.Look();
        }
        Assert.Equal((null, null, 1), await Works(ana));
        Assert.Equal("Nobody got to me.", (await ana.Message(waiting))!.Text);
    }

    // ---- accounts and people ----

    [PlanningFact]
    public async Task ADisconnectedAccountKeepsItsMessagesAndGoesOnWhenItComesBack()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var first = mailbox.Receives(Sam, "Lunch", "On Friday?");
        await app.Look();
        app.Connections.Disconnect(ana.Id, "google");
        app.Gmail.Forget();
        var meanwhile = mailbox.Receives(Sam, "Re: Lunch", "Hello?", first);
        await app.Pass(TimeSpan.FromMinutes(15));
        Assert.Empty(app.Gmail.Calls);
        var shown = await ana.Shown();
        Assert.Equal((false, "email_disconnected", 1), (shown.Connected, shown.Error, shown.Messages));
        // Everything stays readable, and the conversation says why no answer is possible.
        var thread = await ana.Thread(first);
        Assert.Equal("On Friday?", Assert.Single(thread.Messages).Text);
        Assert.Equal("disconnected", thread.Problem);

        // Another account is another mailbox, which the user agrees to by itself.
        var other = await ana.Mailbox("ana.other@example.test", keep: false);
        other.Receives(Sam, "Elsewhere", "Not the same account.");
        await app.Pass(TimeSpan.FromMinutes(15));
        Assert.Empty(app.Gmail.Calls);
        Assert.Null((await ana.Shown("ana.other@example.test")).KeptUtc);

        // The first one goes on where it stopped.
        app.Connections.Connect(ana.Id, "google", MessageOwner.Address, true, mailbox.Token);
        await app.Pass(TimeSpan.FromMinutes(15));
        Assert.Equal("answer", await ana.Taken(meanwhile));
        thread = await ana.Thread(first);
        Assert.Equal((2, null), (thread.Messages.Length, thread.Problem));
    }

    // Two people know the same Sam, and the IDs of their mailboxes are the same. Nothing of one shows up at the other.
    [PlanningFact]
    public async Task EveryUserSeesOnlyTheirOwnMail()
    {
        await using var app = await MessageHarness.Start(database);
        app.Watch();
        var (ana, ben) = (app.User(), app.User());
        const string bens = "ben@example.test";
        var hers = await ana.Mailbox();
        var his = await ben.Mailbox(bens);
        var toAna = hers.Receives(Sam, "For Ana", "Her words.");
        var toBen = his.Receives(Sam, "For Ben", "Words for Ben.");
        Assert.Equal(toAna.Id, toBen.Id);
        await app.Notice();
        await app.Notice(bens);

        var (first, second) = (await ana.Thread(toAna), await ben.Thread(toBen));
        Assert.Equal(("For Ana", "For Ben"), (first.Thread.Title, second.Thread.Title));
        Assert.NotEqual(first.Thread.ParticipantId, second.Thread.ParticipantId);
        Assert.Equal((1, 1), ((await ana.Messages()).Unread, (await ben.Messages()).Unread));
        await MessageHarness.Refused("message_thread_missing", 404, () => ben.Thread(first.Thread.Id));
        await MessageHarness.Refused("message_missing", 404, () =>
            ben.Do(service => service.Message(first.Messages[0].Id, default))
        );
        await MessageHarness.Refused("message_account_missing", 404, () =>
            ben.Email(service => service.Keep(ana.Account(), new(true, MessageNotices.Keeping), default))
        );
        Assert.Empty((await ben.Threads(new(Search: "Her words"))).Items);

        // Two users can share a mailbox. Each has a position and a copy of their own.
        app.Connections.Connect(ben.Id, "google", MessageOwner.Address, true, hers.Token);
        await ben.Keep(MessageOwner.Address);
        await app.Tick();
        var shared = hers.Receives(Sam, "For both", "Who reads this?");
        await app.Notice();
        Assert.Equal("answer", await ana.Taken(shared));
        Assert.Equal("answer", await ben.Taken(shared));
        Assert.NotEqual((await ana.Thread(shared)).Thread.Id, (await ben.Thread(shared)).Thread.Id);
    }

    // ---- what is stored ----

    [PlanningFact]
    public async Task NothingReadableIsStoredOrLogged()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(
            Sam,
            "Violet umbrella",
            "Bring the turquoise ladder.\n\n> An earlier crimson word.",
            files: [FakeFile.Of("magenta.txt", "north")],
            cc: Lee
        );
        await app.Look();
        var thread = await ana.Thread(mail);
        await ana.Do(service =>
            service.Reply(new(ThreadId: thread.Thread.Id), new("The ochre one?"), default)
        );
        await app.Look();
        string[] words =
        [
            "umbrella",
            "turquoise",
            "crimson",
            "magenta",
            "ochre",
            "Sam Guest",
            "sam@example.test",
            "lee@example.test",
        ];
        var stored = await app.Database.Dump();
        Assert.All(words, word => Assert.DoesNotContain(word, stored, StringComparison.OrdinalIgnoreCase));
        Assert.All(words, word =>
            Assert.DoesNotContain(word, app.Log.Text, StringComparison.OrdinalIgnoreCase)
        );

        // A new key covers everything, and the conversation is the same.
        await ana.NewKey();
        var after = await ana.Thread(mail);
        Assert.Equal(
            thread.Messages.Select(message => message.Text).Append("The ochre one?"),
            after.Messages.Select(message => message.Text)
        );
        Assert.Equal(("Violet umbrella", "Sam Guest"), (after.Thread.Title, after.Thread.Participant));
        Assert.Equal("magenta.txt", after.Messages[0].Email!.Files[0].FileName);
        Assert.Contains("crimson", after.Messages[0].Email!.Quoted);
    }
}
