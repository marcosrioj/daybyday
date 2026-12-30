using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Settings;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Common.Domain;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// What a user chooses about OpenAI: for everything, for a channel and for one account, and what comes of it for the messages.
[Collection("planning")]
public sealed class MessageAiSettingsTests(PlanningDatabase database)
{
    private const string Sam = "Sam Guest <sam@example.test>";
    private const string Other = "ana" + Postbox.Domain;

    private static Task<MessageHarness> Start(PlanningDatabase database) =>
        MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);

    private static Task<bool> Save(MessageHarness app, MessageOwner owner, MessageAiRequestDto request) =>
        app.As<IMessageSettingsService, bool>(owner.Id, service => service.ChangeAi(request, default));

    // Choices for everything, or for a whole channel. They never include an agreement.
    private static async Task Wide(
        MessageHarness app,
        MessageOwner owner,
        string channel,
        Func<MessageAiRequestDto, MessageAiRequestDto> change
    ) => await Save(app, owner, change(MessageAi.Same(await owner.Ai(channel, account: false))));

    private static MessageAiRequestDto Adds(MessageAiRequestDto settings) =>
        settings with
        {
            Sorting = true,
            Creation = PreferenceEntry.Automatic,
        };

    private static (string Value, string Origin, string State, string? Reason) Of(
        MessageAiScopeDto scope,
        string operation
    )
    {
        var row = scope.Of(operation);
        return (row.Value, row.Origin, row.State, row.Reason);
    }

    private static string? Reason(MessageDto message, string stage = MessageStages.Sorting) =>
        message.Outcomes.SingleOrDefault(step => step.Stage == stage)?.Reason;

    // ---- two accounts ----

    // A choice for everything, another one for one account, and a pause. Everything is there again when the page is loaded anew.
    [PlanningFact]
    public async Task TwoAccountsFollowTheWiderChoiceUntilTheyHaveTheirOwn()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var (gmail, postbox) = (await ana.Mailbox(), await ana.Mailbox(Other));
        var (first, second) = (ana.Account(), ana.Account(Other));
        await Wide(app, ana, "", Adds);
        // Nobody reads anything before the user allows it for the account.
        gmail.Receives(Sam, "One", "Send me the file.");
        await app.Look();
        Assert.Empty(app.OpenAi.Prompts);
        Assert.Equal(
            ("on", "personal", "permission", "not_allowed"),
            Of(await ana.Ai(first), MessageOperations.Sorting)
        );

        await ana.Allow(settings => settings, first);
        await ana.Allow(settings => settings with { Creation = PreferenceEntry.Review }, second);
        Assert.Equal(
            ("automatic", "personal", "enabled", null),
            Of(await ana.Ai(first), MessageOperations.Creation)
        );
        Assert.Equal(
            ("review", "account", "enabled", null),
            Of(await ana.Ai(second), MessageOperations.Creation)
        );
        new EmailRoute(app, ana, gmail).Decides("task", title: "Send the file");
        var mine = gmail.Receives(Sam, "Two", "Send me the file.");
        await app.Look();
        new EmailRoute(app, ana, postbox).Decides("task", title: "Call Sam");
        var theirs = postbox.Receives(Sam, "Three", "Please call me.");
        await app.Look();
        Assert.Equal(
            (MessageEntry.Created, MessageEntry.Offered),
            (
                (await ana.Message(mine, MessageOwner.Address))!.Effect!.Outcome,
                (await ana.Message(theirs, Other))!.Effect!.Outcome
            )
        );
        Assert.Equal("Send the file", Assert.Single(await ana.Todos()).Title);

        // The channel says something else. The account that has its own choice keeps it, and the other one follows.
        await Wide(app, ana, MessageChannels.Email, settings =>
            settings with
            {
                Creation = PreferenceEntry.Off,
            }
        );
        Assert.Equal(
            ("off", "channel", "disabled", null),
            Of(await ana.Ai(first), MessageOperations.Creation)
        );
        Assert.Equal(
            ("review", "account", "enabled", null),
            Of(await ana.Ai(second), MessageOperations.Creation)
        );
        Assert.Equal(("on", "personal", "enabled", null), Of(await ana.Ai(first), MessageOperations.Sorting));

        // A pause of one account changes no choice and nothing for the other one.
        await ana.Allow(settings => settings with { Paused = true }, second);
        Assert.Equal(
            ("review", "account", "paused", "paused"),
            Of(await ana.Ai(second), MessageOperations.Creation)
        );
        Assert.Equal("enabled", (await ana.Ai(first)).Of(MessageOperations.Sorting).State);
        var before = app.OpenAi.Prompts.Count;
        var held = postbox.Receives(Sam, "Four", "Please call me again.");
        await app.Look();
        Assert.Equal(
            (before, "paused"),
            (app.OpenAi.Prompts.Count, Reason((await ana.Message(held, Other))!))
        );
        await ana.Allow(settings => settings with { Paused = false }, second);
        Assert.Equal(
            ("review", "account", "enabled", null),
            Of(await ana.Ai(second), MessageOperations.Creation)
        );
        // What waited meanwhile is not read afterwards.
        await app.Look();
        Assert.Equal(before, app.OpenAi.Prompts.Count);

        // Taking the own choice back returns to the wider one.
        await ana.Allow(settings => settings with { Creation = null }, second);
        Assert.Equal(
            ("off", "channel", "disabled", null),
            Of(await ana.Ai(second), MessageOperations.Creation)
        );
        await Wide(app, ana, MessageChannels.Email, settings => settings with { Creation = null });
        Assert.Equal(
            ("automatic", "personal", "enabled", null),
            Of(await ana.Ai(second), MessageOperations.Creation)
        );
    }

    // A message can wait while the user changes their mind. What they say now counts for the next question to OpenAI, and also
    // for the answer that is on its way.
    [PlanningFact]
    public async Task ATurnedOffOperationStopsAlsoForWhatWaits()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var (gmail, postbox) = (await ana.Mailbox(), await ana.Mailbox(Other));
        await ana.Allow(Adds, ana.Account());
        await ana.Allow(Adds, ana.Account(Other));
        new EmailRoute(app, ana, gmail).Decides("task", title: "Send the file");
        var asked = gmail.Receives(Sam, "One", "Send me the file.");
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var waits = gmail.Receives(Sam, "Two", "And the other one.");
        app.OpenAi.During = () => ana.Allow(settings => settings with { Sorting = false }, ana.Account());
        await app.Look();
        Assert.Single(app.OpenAi.Prompts);
        Assert.Equal("changed", Reason((await ana.Message(asked, MessageOwner.Address))!));
        Assert.Equal("sorting_off", Reason((await ana.Message(waits, MessageOwner.Address))!));
        Assert.Empty(await ana.Todos());

        new EmailRoute(app, ana, postbox).Decides("task", title: "Call Sam");
        var other = postbox.Receives(Sam, "Three", "Please call me.");
        await app.Look();
        Assert.Equal(MessageEntry.Created, (await ana.Message(other, Other))!.Effect!.Outcome);
        Assert.Equal(2, app.OpenAi.Prompts.Count);
    }

    // The user connects another account a month later. The choices for everything are there, and the permission is not.
    [PlanningFact]
    public async Task ANewAccountIsNeverReadByAnEarlierPermission()
    {
        await using var app = await Start(database);
        var ana = app.User();
        await ana.Mailbox();
        await Wide(app, ana, "", Adds);
        await ana.Allow(settings => settings, ana.Account());
        await app.Pass(TimeSpan.FromDays(30));
        var postbox = await ana.Mailbox(Other);
        var mail = postbox.Receives(Sam, "Hello", "Send me the file.");
        await app.Look();
        Assert.Empty(app.OpenAi.Prompts);
        Assert.Equal("not_allowed", Reason((await ana.Message(mail, Other))!));
        var scope = await ana.Ai(ana.Account(Other));
        Assert.Equal((null, "permission"), (scope.AllowedUtc, scope.Of(MessageOperations.Sorting).State));

        // The same account that comes back is the one that the user allowed.
        app.Connections.Disconnect(ana.Id, "google");
        await app.Look();
        Assert.DoesNotContain((await ana.Ai()).Scopes, item => item.AccountId == ana.Account());
        await ana.Mailbox();
        Assert.Equal("enabled", (await ana.Ai(ana.Account())).Of(MessageOperations.Sorting).State);
        // Another account of the same service is another one.
        app.Connections.Disconnect(ana.Id, "google");
        await ana.Mailbox("second@example.test");
        Assert.Equal(
            "permission",
            (await ana.Ai(ana.Account("second@example.test"))).Of(MessageOperations.Sorting).State
        );
    }

    // ---- what the server checks ----

    [PlanningFact]
    public async Task TheSettingsRefuseWhatCannotBe()
    {
        await using var app = await Start(database);
        var (ana, ben) = (app.User(), app.User());
        await ana.Mailbox();
        await ben.Mailbox("ben@example.test");
        var account = ana.Account();
        var own = MessageAi.Same(await ana.Ai(account)) with { Allowed = true };
        var wide = MessageAi.Same(await ana.Ai("", account: false));
        Assert.False(wide.Allowed);
        (MessageAiRequestDto Request, string Field)[] wrong =
        [
            (wide with { Allowed = true }, "allowed"),
            (wide with { AccountId = account }, "accountId"),
            (wide with { Channel = "fax" }, "channel"),
            (own with { Creation = "always" }, "creation"),
            (own with { Zone = "Nowhere/Place" }, "zone"),
            // A phone has a time zone of its own, and a second one here would do nothing.
            (wide with { Channel = MessageChannels.Sms, Zone = MessageHarness.Zone }, "zone"),
            (own with { TaskListId = new('x', 513) }, "taskListId"),
        ];
        foreach (var (request, field) in wrong)
        {
            var error = await MessageHarness.Refused("invalid_message", 422, () => Save(app, ana, request));
            Assert.Equal(field, error.Details!["field"]);
        }
        await MessageHarness.Refused("message_notice_changed", 409, () =>
            Save(app, ana, own with { NoticeVersion = "2020-01-01" })
        );
        await MessageHarness.Refused("message_notice_changed", 409, () =>
            Save(app, ana, own with { NoticeVersion = null })
        );
        await MessageHarness.Refused("message_account_missing", 404, () =>
            Save(app, ana, own with { AccountId = ben.Account("ben@example.test") })
        );
        await MessageHarness.Refused("message_account_missing", 404, () =>
            Save(app, ana, own with { Channel = MessageChannels.Sms })
        );
        await MessageHarness.Refused("revision_conflict", 409, () =>
            Save(app, ana, own with { Version = 3 })
        );
        Assert.Null((await ana.Ai(account)).AllowedUtc);
        Assert.DoesNotContain("messages_ai_update", await ana.Actions());

        // Two pages save at the same time. The second one sees first what changed.
        await Save(app, ana, own with { Sorting = true });
        await MessageHarness.Refused("revision_conflict", 409, () =>
            Save(app, ana, own with { Replies = true })
        );
        var saved = await ana.Ai(account);
        Assert.Equal(
            (1, "on", null),
            (
                saved.Version,
                saved.Of(MessageOperations.Sorting).Choice,
                saved.Of(MessageOperations.Replies).Choice
            )
        );
        // Nobody else has anything of it.
        Assert.All((await ben.Ai()).Scopes, scope =>
            Assert.All(scope.Operations, operation => Assert.Null(operation.Choice))
        );
    }

    [PlanningFact]
    public async Task AChangeIsInTheActivityInWordsThatAUserKnows()
    {
        await using var app = await Start(database);
        var ana = app.User();
        await ana.Mailbox();
        await ana.Allow(settings => Adds(settings) with { Zone = MessageHarness.Zone }, ana.Account());
        var entry = (await app.Activity(ana.Id)).Items.First(item => item.Action == "messages_ai_update");
        var changes = await app.Changes(ana.Id, entry.Id);
        Assert.Equal(
            [
                ("Applies to", null, "This mailbox"),
                ("OpenAI may read the messages", "No", "Yes"),
                ("Sort messages", "As in the wider setting", "On"),
                ("Add tasks and events", "As in the wider setting", "By itself"),
                ("Time zone", "As in the wider setting", MessageHarness.Zone),
            ],
            changes.Select(change => (change.Field, change.Before, change.After))
        );
    }

    // Before Messages, the user could only say that OpenAI sorts their email. That goes on, and everything else asks first.
    [PlanningFact]
    public async Task AnAgreementFromBeforeGoesOnWithoutGrowing()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        await ana.Allow(
            settings =>
                Adds(settings) with
                {
                    Replies = false,
                    Matching = false,
                    Confirmations = false,
                    Actions = false,
                    Relay = false,
                    Linking = false,
                    Suggestions = false,
                },
            ana.Account()
        );
        await app.Database.Maintain("update messages.preferences set allowed_notice = 'former';");
        var scope = await ana.Ai(ana.Account());
        Assert.True(scope.Former);
        Assert.Equal("enabled", scope.Of(MessageOperations.Sorting).State);
        new EmailRoute(app, ana, mailbox).Decides("task", title: "Send the file");
        mailbox.Receives(Sam, "One", "Send me the file.");
        await app.Look();
        Assert.Single(await ana.Todos());

        // Turning something off, or changing the time zone, needs no new agreement. Turning something on does.
        var same = MessageAi.Same(scope) with { NoticeVersion = null };
        await Save(app, ana, same with { Zone = "America/Vancouver" });
        scope = await ana.Ai(ana.Account());
        Assert.True(scope.Former);
        same = same with { Version = scope.Version, Zone = "America/Vancouver" };
        await MessageHarness.Refused("message_notice_changed", 409, () =>
            Save(app, ana, same with { Suggestions = true })
        );
        await MessageHarness.Refused("message_notice_changed", 409, () =>
            Save(app, ana, same with { Replies = null })
        );
        await Save(app, ana, same with { Suggestions = true, NoticeVersion = MessageNotices.Reading });
        scope = await ana.Ai(ana.Account());
        Assert.Equal((false, "enabled"), (scope.Former, scope.Of(MessageOperations.Suggestions).State));
    }

    // ---- what an admin set, and how much is used ----

    [PlanningFact]
    public async Task EachChannelShowsItsModelAndWhyItIsNotReady()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Simulation, Postbox.Add);
        var ana = await app.Owner("+14165550110");
        await ana.Mailbox();
        app.OpenAi.Current = new(
            new(true, null, "email-model", "high"),
            new(false, "openai_key_required", "sms-model", "low")
        );
        await ana.Allow(Adds, ana.Account());
        await ana.Reads();
        var scopes = (await ana.Ai()).Scopes;
        Assert.Equal(["", "email", "email", "sms", "sms"], scopes.Select(scope => scope.Channel));
        Assert.Equal([true, true, false, true, false], scopes.Select(scope => scope.AccountId == null));
        Assert.Equal(
            ["email-model", "email-model", "email-model", "sms-model", "sms-model"],
            scopes.Select(scope => scope.Model)
        );
        Assert.Equal(["high", "high", "high", "low", "low"], scopes.Select(scope => scope.Effort));
        Assert.Equal(("on", "account", "enabled", null), Of(scopes[2], MessageOperations.Sorting));
        Assert.Equal(
            ("on", "account", "unavailable", "openai_key_required"),
            Of(scopes[4], MessageOperations.Replies)
        );
        // The number of the phone is never shown whole.
        Assert.Equal(("simulated", "+1 ••• ••• 0110"), (scopes[4].Provider, scopes[4].Account));
        Assert.Equal((null, null), (scopes[0].Account, scopes[1].Account));
        // Texts use the time zone in the settings of the phone.
        Assert.Equal(
            ["default", "default", "default", null, null],
            scopes.Select(scope => scope.Zone?.Origin)
        );
    }

    // The limits count for the user and for each writer, whatever way the messages take.
    [PlanningFact]
    public async Task NobodyGetsMoreByTakingAnotherWay()
    {
        await using var app = await Start(database);
        app.Settings[Variables.OpenAiSenderDaily] = "2";
        app.Settings[Variables.OpenAiSortingDaily] = "4";
        var (ana, ben) = (app.User(), app.User());
        var (gmail, postbox) = (await ana.Mailbox(), await ana.Mailbox(Other));
        await ana.Allow(Adds, ana.Account());
        await ana.Allow(Adds, ana.Account(Other));
        var route = new EmailRoute(app, ana, gmail);
        async Task<string?> Sorted(FakeMailbox mailbox, string from, int number)
        {
            route.Decides();
            var mail = mailbox.Receives(from, $"Number {number}", $"Text {number}");
            await app.Look();
            app.OpenAi.Answers.Clear();
            return Reason((await ana.Message(mail, mailbox == gmail ? MessageOwner.Address : Other))!);
        }
        Assert.Null(await Sorted(gmail, Sam, 1));
        Assert.Null(await Sorted(postbox, Sam, 2));
        Assert.Equal("reading_limit", await Sorted(gmail, Sam, 3));
        Assert.Equal("reading_limit", await Sorted(postbox, Sam, 4));
        Assert.Null(await Sorted(gmail, "Lee <lee@example.test>", 5));
        Assert.Null(await Sorted(postbox, "Max <max@example.test>", 6));
        Assert.Equal("reading_limit", await Sorted(gmail, "Kim <kim@example.test>", 7));
        Assert.Equal(4, app.OpenAi.Prompts.Count);
        var used = (await ana.Ai()).Limits.Single(limit =>
            limit is { Operation: MessageOperations.Sorting, Channel: "" }
        );
        Assert.Equal((4, 4), (used.Used, used.Limit));
        // Another user has their own.
        Assert.All((await ben.Ai()).Limits, limit => Assert.Equal(0, limit.Used));
        await app.Pass(TimeSpan.FromDays(1));
        Assert.Null(await Sorted(gmail, Sam, 8));
    }

    // ---- what happened lately ----

    [PlanningFact]
    public async Task TheActivityCountsEachStepAndNamesWhatFailed()
    {
        await using var app = await Start(database);
        var (ana, ben) = (app.User(), app.User());
        var (gmail, postbox) = (await ana.Mailbox(), await ana.Mailbox(Other));
        await ana.Allow(Adds, ana.Account());
        var route = new EmailRoute(app, ana, gmail);
        route.Decides("task", title: "Send the file");
        gmail.Receives(Sam, "One", "Send me the file.");
        await app.Look();
        route.Decides();
        gmail.Receives(Sam, "Two", "Thank you!");
        await app.Look();
        // OpenAI has no more to say, as when its quota is used up.
        var failed = gmail.Receives(Sam, "Three", "One more thing.");
        await app.Look();
        // Nobody wrote this one to the user, so there is no step that sorting took or left out.
        gmail.Receives(
            "News <news@example.test>",
            "News",
            "Weekly.",
            headers: ("List-Id", "<news.example.test>")
        );
        postbox.Receives(Sam, "Four", "Nobody looks at this one.");
        await app.Look();

        Task<MessageActivityDto> Activity(MessageOwner owner, string? agent = null, params string[] scopes) =>
            app.As<IMessageSettingsService, MessageActivityDto>(
                owner.Id,
                service => service.Activity(default),
                agent,
                scopes
            );
        var activity = await Activity(ana);
        Assert.Equal(7, activity.Days);
        var sorting = activity
            .Counts.Where(row => row.Stage == MessageStages.Sorting)
            .Select(row => (Here: row.AccountId == ana.Account(), row.Status, row.Actor, row.Count))
            .ToHashSet();
        Assert.Equal(
            [
                (true, MessageResults.Created, OutcomeEntry.Ai, 1),
                (true, MessageResults.Ignored, OutcomeEntry.Ai, 1),
                (true, MessageResults.Failed, OutcomeEntry.Ai, 1),
                (false, MessageResults.Skipped, OutcomeEntry.Rule, 1),
            ],
            sorting
        );
        var failure = Assert.Single(activity.Failures);
        Assert.Equal((await ana.Message(failed, MessageOwner.Address))!.Id, failure.MessageId);
        Assert.Equal((MessageStages.Sorting, "openai_quota"), (failure.Stage, failure.Reason));
        Assert.Equal((ana.Account(), null), (failure.AccountId, failure.Link));

        // One that failed before DayByDay kept messages came with the upgrade as an ID, which its mailbox can open.
        await using (var db = app.Db(ana.Id))
        {
            db.Receipts.AddRange(Former("former1", ana.Account()), Former("former2", null));
            await db.SaveChangesAsync();
        }
        var former = (await Activity(ana)).Failures.Where(row => row.MessageId == null).ToArray();
        Assert.Equal(2, former.Length);
        Assert.All(former, row =>
            Assert.Equal((MessageStages.Sorting, "openai_timeout"), (row.Stage, row.Reason))
        );
        Assert.EndsWith("#all/former1", former.Single(row => row.AccountId == ana.Account()).Link);
        Assert.Null(former.Single(row => row.AccountId == null).Link);

        ReceiptEntry Former(string id, Guid? mailbox) =>
            new()
            {
                Id = Guid.NewGuid(),
                UserId = ana.Id,
                Channel = MessageChannels.Email,
                MailboxId = mailbox,
                Provider = "google",
                Account = mailbox?.ToString("N") ?? $"unbound:{ana.Id:N}",
                ExternalId = id,
                Sender = "",
                State = ReceiptEntry.Done,
                Outcome = ReceiptEntry.Failed,
                Reason = "openai_timeout",
                CreatedUtc = app.Clock.Now,
                FinishedUtc = app.Clock.Now,
            };

        Assert.Empty((await Activity(ben)).Counts);
        Assert.Empty((await Activity(ben)).Failures);
        // An assistant that may only read text messages learns nothing about the email.
        var narrow = await Activity(ana, "Sample assistant", McpScopes.SmsRead);
        Assert.Empty(narrow.Counts);
        Assert.Empty(narrow.Failures);
        await app.Pass(TimeSpan.FromDays(8));
        activity = await Activity(ana);
        Assert.Empty(activity.Counts);
        Assert.Empty(activity.Failures);
    }
}
