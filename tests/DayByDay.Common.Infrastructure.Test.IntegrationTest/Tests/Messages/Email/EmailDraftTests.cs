using System.Net;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Security.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Email;

// A draft waits here and in the mailbox, where the user can change, send and delete it as well. What is sent is always what
// was shown last.
[Collection("planning")]
public sealed class EmailDraftTests(PlanningDatabase database)
{
    private const string Lee = "Lee Sample <lee@example.test>";
    private const string Create = "POST /upload/drafts";
    private const string Change = "PUT /upload/drafts/";
    private const string Send = "POST /drafts/send";

    private static readonly EmailDraftRequestDto Plan = new("Draft text.", "Plan", ["first@example.test"]);

    private static Task<MessageHarness> Start(PlanningDatabase database) =>
        MessageHarness.Start(database, SmsModes.Disabled);

    private static Task<MessageDraftResultDto> New(MessageOwner owner, EmailDraftRequestDto request) =>
        owner.Do(service => service.CreateDraft(new(request), default));

    private static Task<MessageDraftResultDto> Edit(
        MessageOwner owner,
        Guid draft,
        EmailDraftUpdateRequestDto request
    ) => owner.Do(service => service.UpdateDraft(new(draft), new(request), default));

    private static Task<MessageDraftDto> Read(MessageOwner owner, Guid draft) =>
        owner.Do(service => service.Draft(draft, default));

    private static Task<MessageSendResultDto> Sends(
        MessageOwner owner,
        Guid draft,
        string? approval = null
    ) => owner.Do(service => service.SendDraft(new(draft), new(approval), default));

    private static Task<bool> Delete(MessageOwner owner, Guid draft) =>
        owner.Do(service => service.DeleteDraft(new(draft), default));

    private static async Task Fails(Func<Task> act, string code, int status = 422)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(act);
        Assert.Equal((code, status), (error.Message, error.Status));
    }

    private static async Task<int> Stored(MessageHarness app, MessageOwner owner) =>
        (await app.Store.List($"messages/{owner.Id:N}/", default)).Length;

    // What one change of the newest entry in the log was before and after.
    private static async Task<(string Action, string? Before, string? After)> Last(
        MessageHarness app,
        MessageOwner owner,
        string field
    )
    {
        var entry = (await app.Activity(owner.Id)).Items[0];
        var change = (await app.Changes(owner.Id, entry.Id)).Single(item => item.Field == field);
        return (entry.Action, change.Before, change.After);
    }

    [PlanningFact]
    public async Task ExpiringOneArrivalKeepsTheReplyDraftAndTheNewerEmail()
    {
        await using var way = (EmailRoute)await MessageRoute.Start(database, MessageRoute.Gmail);
        var (app, ana) = (way.App, way.Owner);
        await ana.Sorts(MessageChannels.Email, PreferenceEntry.Review);
        way.Decides("task", title: "Call Lee");
        await way.Hears("Lee", "Please call me.");
        var first = await way.Last();
        var thread = first.ThreadId!.Value;
        await app.Pass(TimeSpan.FromDays(4));
        way.Decides();
        await way.Answers(thread, "Lee", "Thank you.");
        var draft = await New(ana, new("Still writing.", ReplyToId: first.Id));
        await app.Pass(TimeSpan.FromDays(3));
        var kept = await ana.Thread(thread);
        Assert.Equal((1, false), (kept.Thread.Unread, kept.Thread.NeedsReview));
        Assert.DoesNotContain(kept.Messages, message => message.Id == first.Id);
        Assert.Contains(kept.Messages, message => message.Text == "Thank you.");
        Assert.Equal(draft.Id, (await Read(ana, draft.Id)).Id);
        await app.Pass(TimeSpan.FromDays(4));
        Assert.Equal(0, (await ana.Thread(thread)).Thread.Unread);
        Assert.Equal(draft.Id, Assert.Single((await ana.Thread(thread)).Messages).Id);
        Assert.Single(way.Mailbox.Waiting);
    }

    [PlanningFact]
    public async Task ADraftIsInTheMailboxTooAndIsSentFromThereOnce()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var draft = await New(ana, Plan with { Attachments = [new("a.txt", Text: "one")] });
        var waiting = Assert.Single(mailbox.Waiting);
        Assert.Equal(
            ("Plan", "Draft text.", "a.txt"),
            (waiting.Subject, waiting.Text, waiting.Files[0].Name)
        );
        Assert.Equal(0, await Stored(app, ana));
        Assert.Equal((1, "Plan"), (draft.Version, draft.Preview!.Email!.Subject));
        Assert.Equal(("messages_draft_create", null, "Draft text."), await Last(app, ana, "Body"));
        var list = await ana.Do(service => service.Drafts(new(), default));
        Assert.Equal((1, draft.Id, "Plan"), (list.Total, list.Items[0].Id, list.Items[0].Subject));
        Assert.Equal((1, 0), ((await ana.Messages()).Drafts, (await ana.Messages()).Unread));

        // Files that a change does not mention stay, and so does the subject.
        var next = await Edit(
            ana,
            draft.Id,
            new(1, "Edited text.", To: ["first@example.test", "second@example.test"])
        );
        waiting = Assert.Single(mailbox.Waiting);
        Assert.Equal(
            ("Plan", "Edited text.", "a.txt"),
            (waiting.Subject, waiting.Text, Assert.Single(waiting.Files).Name)
        );
        Assert.Equal(["first@example.test", "second@example.test"], waiting.To);
        Assert.Equal(2, next.Version);
        Assert.Equal(("messages_draft_update", "Draft text.", "Edited text."), await Last(app, ana, "Body"));
        await Fails(() => Edit(ana, draft.Id, new(1, "Old.")), "revision_conflict", 409);
        await Fails(
            () => Sends(ana, draft.Id, draft.Preview.Email.Approval),
            "message_approval_changed",
            409
        );

        var shown = await Read(ana, draft.Id);
        Assert.Equal((2, "Edited text."), (shown.Version, shown.Text));
        Assert.Equal(["a.txt"], shown.Preview.Email!.Files.Select(file => file.FileName));
        var approval = shown.Preview.Email.Approval;
        var both = await Task.WhenAll(Try(), Try());
        Assert.Contains("sent", both);
        Assert.All(both, answer => Assert.Contains(answer, new[] { "sent", "message_draft_sent" }));
        var sent = Assert.Single(mailbox.Sent);
        Assert.Equal(("Edited text.", "a.txt"), (sent.Text, sent.Files[0].Name));
        Assert.Empty(mailbox.Drafts);
        Assert.Equal((1, 0), (app.Gmail.Count(Send), app.Gmail.Count("POST /upload/messages/send")));
        Assert.Equal(draft.Id, (await Sends(ana, draft.Id, approval)).MessageId);
        await Fails(() => Sends(ana, draft.Id), "message_draft_sent", 409);
        await Fails(() => Edit(ana, draft.Id, new(3, "Late.")), "message_draft_sent", 409);
        await Fails(() => Delete(ana, draft.Id), "message_draft_sent", 409);
        await app.Look();
        var message = Assert.Single((await ana.Thread(draft.ThreadId)).Messages);
        Assert.Equal(
            (draft.Id, MessageStates.Sent, false),
            (message.Id, message.State, message.Email!.Missing)
        );
        Assert.Equal(1, app.Gmail.Count(Send));
        Assert.Empty((await ana.Do(service => service.Drafts(new(), default))).Items);

        async Task<string> Try()
        {
            try
            {
                await Sends(ana, draft.Id, approval);
                return "sent";
            }
            catch (ApiErrorException error)
            {
                return error.Message;
            }
        }
    }

    // The answer that saves a draft already has the approval, so nobody has to read the draft again. That holds for one that
    // answers a message, one with files, and for a service that keeps no drafts.
    [PlanningTheory]
    [InlineData(MessageOwner.Address)]
    [InlineData("ana" + Postbox.Domain)]
    public async Task TheApprovalOfASavedDraftSendsIt(string address)
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);
        var ana = app.User();
        var mailbox = await ana.Mailbox(address);
        var asked = mailbox.Receives(Lee, "Parking", "Where can I park?");
        await app.Look();
        var origin = (await ana.Message(asked))!;
        var answer = await New(
            ana,
            new("Behind the house.", ReplyToId: origin.Id, Attachments: [new("map.txt", Text: "Gate 4")])
        );
        var sent = await Sends(ana, answer.Id, answer.Preview!.Email!.Approval);
        Assert.Equal((MessageStates.Accepted, answer.Id), (sent.State, sent.MessageId));

        var changed = await New(ana, Plan with { Attachments = [new("a.txt", Text: "one")] });
        changed = await Edit(ana, changed.Id, new(1, "Edited text.", To: ["first@example.test"]));
        await Fails(
            () => Sends(ana, changed.Id, answer.Preview.Email.Approval),
            "message_approval_changed",
            409
        );
        await Sends(ana, changed.Id, changed.Preview!.Email!.Approval);
        Assert.Equal(
            [("Behind the house.", "map.txt"), ("Edited text.", "a.txt")],
            mailbox.Sent.Select(mail => (mail.Text.Trim(), Assert.Single(mail.Files).Name))
        );
    }

    [PlanningFact]
    public async Task ADeletedDraftLeavesNothingBehind()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var draft = await New(ana, Plan);
        Assert.True(await Delete(ana, draft.Id));
        Assert.Empty(mailbox.Drafts);
        Assert.Equal(("messages_draft_delete", "Draft text.", null), await Last(app, ana, "Body"));
        await Fails(() => Read(ana, draft.Id), "message_draft_missing", 404);
        await Fails(() => ana.Thread(draft.ThreadId), "message_thread_missing", 404);
        await app.Look();
        Assert.Empty((await ana.Threads()).Items);
    }

    // DayByDay may read and send mail and not change it, so nothing of the draft is there.
    [PlanningFact]
    public async Task WithoutThePermissionToChangeTheMailboxADraftWaitsHere()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox(manage: false);
        app.Gmail.Forget();
        var draft = await New(ana, Plan with { Attachments = [new("a.txt", Text: "one")] });
        Assert.Equal((0, 1), (app.Gmail.Calls.Length, await Stored(app, ana)));
        draft = await Edit(ana, draft.Id, new(1, "Edited.", To: ["first@example.test"]));
        // The files are sealed anew with each change, and the ones before are gone.
        Assert.Equal((2, 1), (draft.Version, await Stored(app, ana)));
        var file = (await ana.Thread(draft.ThreadId)).Messages[0].Email!.Files[0];
        Assert.Equal("one", (await ana.Do(service => service.File(draft.Id, file.Id, default))).Text);
        await Sends(ana, draft.Id, draft.Preview!.Email!.Approval);
        var sent = Assert.Single(mailbox.Sent);
        Assert.Equal(("Edited.", "a.txt"), (sent.Text, sent.Files[0].Name));
        Assert.Equal(0, await Stored(app, ana));

        draft = await New(ana, Plan with { Attachments = [new("a.txt", Text: "one")] });
        await Delete(ana, draft.Id);
        Assert.Equal(0, await Stored(app, ana));
        Assert.Equal(["POST /upload/messages/send"], app.Gmail.Calls);
    }

    [PlanningFact]
    public async Task ADraftCanAnswerAMessageAndNeedsARecipientOnlyToBeSent()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(
            Lee,
            "Quarterly plan",
            "Could we review it?",
            to: "ana@example.test, colleague@example.test",
            cc: "cc@example.test"
        );
        await app.Look();
        var original = (await ana.Message(mail))!;
        var answer = await New(ana, new("I will reply soon.", ReplyToId: original.Id, ReplyAll: true));
        Assert.Equal(original.ThreadId, answer.ThreadId);
        var waiting = Assert.Single(mailbox.Waiting);
        Assert.Equal((mail.ThreadId, "Re: Quarterly plan"), (waiting.ThreadId, waiting.Subject));
        Assert.Equal(["lee@example.test", "colleague@example.test"], waiting.To);
        Assert.Equal(["cc@example.test"], waiting.Cc);
        Assert.Equal(mail.Header("Message-ID"), waiting.Header("In-Reply-To"));
        var thread = await ana.Thread(answer.ThreadId);
        Assert.Equal(
            [MessageStates.Received, MessageStates.Draft],
            thread.Messages.Select(item => item.State)
        );
        // Another one in the same conversation, named by the mailbox.
        var second = await New(ana, new("Or by phone.", ReplyToRemoteId: mail.Id));
        Assert.Equal(answer.ThreadId, second.ThreadId);
        await Sends(ana, second.Id);
        Assert.Equal(mail.ThreadId, Assert.Single(mailbox.Sent).ThreadId);

        var empty = await New(ana, new("Only a thought.", "Idea"));
        Assert.Equal("no_recipient", empty.Preview!.Email!.Problem);
        await Fails(() => Sends(ana, empty.Id), "invalid_message");
        await Fails(() => New(ana, new("Text.", "Subject", ReplyToId: original.Id)), "invalid_message");
        await Fails(() => New(ana, new("Text.", "Subject", ReplyAll: true)), "invalid_message");
        await Fails(() => New(ana, new("Text.")), "invalid_message");
        await Fails(() => New(ana, new("Text.", ReplyToId: Guid.NewGuid())), "message_missing", 404);
        Assert.Single(mailbox.Sent);
    }

    // The files that an edit names are the ones of the draft from then on.
    [PlanningFact]
    public async Task AnEditCanChangeTheFilesOfADraft()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var draft = await New(
            ana,
            Plan with
            {
                Attachments = [new("a.txt", Text: "one"), new("b.txt", Text: "two")],
            }
        );
        var files = (await ana.Thread(draft.ThreadId)).Messages[0].Email!.Files;
        Assert.Equal(["a.txt", "b.txt"], files.Select(file => file.FileName));
        await Edit(
            ana,
            draft.Id,
            new(1, "Text.", Attachments: [new(FileId: files[1].Id), new("c.txt", Text: "three")])
        );
        Assert.Equal(["b.txt", "c.txt"], mailbox.Waiting[0].Files.Select(file => file.Name));
        Assert.Equal(
            (
                "messages_draft_update",
                "a.txt (text/plain, 3 bytes); b.txt (text/plain, 3 bytes)",
                "b.txt (text/plain, 3 bytes); c.txt (text/plain, 5 bytes)"
            ),
            await Last(app, ana, "Attachments")
        );
        files = (await ana.Thread(draft.ThreadId)).Messages[0].Email!.Files;
        Assert.Equal("three", (await ana.Do(service => service.File(draft.Id, files[1].Id, default))).Text);
        await Edit(ana, draft.Id, new(2, "Text.", Attachments: []));
        Assert.Empty(mailbox.Waiting[0].Files);
        Assert.Empty((await ana.Thread(draft.ThreadId)).Messages[0].Email!.Files);
    }

    // ---- when the user works on it in the mailbox as well ----

    [PlanningFact]
    public async Task ADraftThatWasChangedThereIsShownAsItIsNow()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var draft = await New(ana, Plan);
        var name = Assert.Single(mailbox.Drafts).Key;
        mailbox.ChangeDraft(name, Written("Changed there.", "Other subject"), null);
        // An approval of what it said before is worth nothing, and a change that does not know the new text is refused.
        await Fails(
            () => Sends(ana, draft.Id, draft.Preview!.Email!.Approval),
            "message_approval_changed",
            409
        );
        await Fails(() => Edit(ana, draft.Id, new(1, "Old.")), "revision_conflict", 409);
        var shown = await Read(ana, draft.Id);
        Assert.Equal(
            (2, "Changed there.", "Other subject"),
            (shown.Version, shown.Text, shown.Preview.Email!.Subject)
        );
        await app.Look();
        var message = Assert.Single((await ana.Thread(draft.ThreadId)).Messages);
        Assert.Equal((MessageStates.Draft, false), (message.State, message.Email!.Missing));
        await Sends(ana, draft.Id, shown.Preview.Email.Approval);
        Assert.Equal("Changed there.", Assert.Single(mailbox.Sent).Text);
    }

    private static FakeMail Written(string text, string subject) =>
        new()
        {
            Text = text,
            Headers = [("From", MessageOwner.Address), ("To", "first@example.test"), ("Subject", subject)],
        };

    // Between the approval and the moment of sending the user changes it there. The mailbox would send the new text.
    [PlanningFact]
    public async Task ADraftThatChangesAtTheLastMomentStaysADraft()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var draft = await New(ana, Plan);
        var name = Assert.Single(mailbox.Drafts).Key;
        var reads = 0;
        app.Gmail.During = call =>
        {
            if (call == $"GET /drafts/{name}" && ++reads == 2)
            {
                mailbox.ChangeDraft(name, Written("Changed there.", "Plan"), null);
            }
            return Task.CompletedTask;
        };
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Sends(ana, draft.Id, draft.Preview!.Email!.Approval)
        );
        Assert.Equal(("revision_conflict", 409), (error.Message, error.Status));
        Assert.Empty(mailbox.Sent);
        Assert.DoesNotContain("messages_send", await ana.Actions());
        app.Gmail.During = null;
        var thread = await ana.Thread(draft.ThreadId);
        Assert.Equal(
            (MessageStates.Draft, "draft_changed", true),
            (thread.Messages[0].State, thread.Messages[0].Reason, thread.Thread.NeedsReview)
        );
        // The user looks at it and approves what it says now.
        var shown = await Read(ana, draft.Id);
        Assert.Equal("Changed there.", shown.Text);
        await Sends(ana, draft.Id, shown.Preview.Email!.Approval);
        Assert.Equal("Changed there.", Assert.Single(mailbox.Sent).Text);
        thread = await ana.Thread(draft.ThreadId);
        Assert.Equal((null, false), (thread.Messages[0].Reason, thread.Thread.NeedsReview));
    }

    [PlanningFact]
    public async Task ADraftThatWasSentOrDeletedThereCannotBeSentAgain()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        // The user pressed Send there. The next look finds it among the sent mail.
        var sent = await New(ana, Plan);
        mailbox.SendDraft(Assert.Single(mailbox.Drafts).Key);
        Assert.Equal("draft_gone", (await Read(ana, sent.Id)).Preview.Email!.Problem);
        await Fails(() => Sends(ana, sent.Id), "email_draft_gone", 409);
        await Fails(() => Edit(ana, sent.Id, new(1, "More.")), "email_draft_gone", 409);
        await app.Look();
        Assert.Equal(MessageStates.Sent, Assert.Single((await ana.Thread(sent.ThreadId)).Messages).State);

        // The user deleted it there. The copy here goes when they say so.
        var gone = await New(ana, Plan with { Subject = "Other" });
        mailbox.DeleteDraft(Assert.Single(mailbox.Drafts).Key);
        await app.Look();
        Assert.Equal("draft_gone", (await Read(ana, gone.Id)).Preview.Email!.Problem);
        Assert.True(await Delete(ana, gone.Id));
        Assert.Single((await ana.Threads()).Items);
        Assert.Single(mailbox.Sent);

        // It disappears between the approval and the moment of sending.
        var last = await New(ana, Plan with { Subject = "Last" });
        var name = Assert.Single(mailbox.Drafts).Key;
        var reads = 0;
        app.Gmail.During = call =>
        {
            if (call == $"GET /drafts/{name}" && ++reads == 2)
            {
                mailbox.DeleteDraft(name);
            }
            return Task.CompletedTask;
        };
        await Fails(() => Sends(ana, last.Id), "email_draft_gone", 409);
        Assert.Single(mailbox.Sent);
        Assert.Equal(
            (MessageStates.Failed, "email_draft_gone"),
            (
                (await ana.Thread(last.ThreadId)).Messages[0].State,
                (await ana.Thread(last.ThreadId)).Messages[0].Reason
            )
        );
    }

    // Drafts that the user began elsewhere are listed, read, changed, sent and deleted by their name in the mailbox.
    [PlanningFact]
    public async Task ADraftOfTheMailboxCanBeUsedHere()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var first = mailbox.AddDraft(Written("Begun there.", "Holiday"), null);
        var second = mailbox.AddDraft(Written("Another.", "Invoice"), null);
        var found = (
            await ana.Do(service => service.FindDrafts(new(Mailbox: true, Limit: 1), default))
        ).Mailbox!;
        Assert.Equal((1, true), (found.Drafts.Length, found.NextPageToken != null));
        found = (
            await ana.Do(service => service.FindDrafts(new(Mailbox: true, Query: "holiday"), default))
        ).Mailbox!;
        Assert.Equal(
            (first, "Holiday"),
            (Assert.Single(found.Drafts).RemoteDraftId, found.Drafts[0].Message.Subject)
        );
        var read = (await ana.Do(service => service.ReadDraft(new(RemoteId: first), default))).Mailbox!;
        Assert.Equal((null, "Begun there."), (read.DraftId, read.Message.Body));
        // Reading saved nothing here.
        Assert.Empty((await ana.Threads()).Items);

        var changed = await ana.Do(service =>
            service.UpdateDraft(
                new(RemoteId: first),
                new(new(0, "Finished here.", To: ["first@example.test"])),
                default
            )
        );
        Assert.Equal("Finished here.", mailbox.Get(mailbox.Drafts[first]).Text);
        read = (await ana.Do(service => service.ReadDraft(new(RemoteId: first), default))).Mailbox!;
        Assert.Equal(changed.Id, read.DraftId);
        // Without the version it would write over what was changed here since.
        await Fails(
            () =>
                ana.Do(service => service.UpdateDraft(new(RemoteId: first), new(new(0, "Blind.")), default)),
            "revision_conflict",
            409
        );
        var sent = await ana.Do(service => service.SendDraft(new(RemoteId: first), new(), default));
        Assert.Equal(changed.Id, sent.MessageId);
        Assert.Equal("Finished here.", Assert.Single(mailbox.Sent).Text);
        Assert.True(await ana.Do(service => service.DeleteDraft(new(RemoteId: second), default)));
        Assert.Empty(mailbox.Drafts);
        await Fails(
            () => ana.Do(service => service.SendDraft(new(RemoteId: second), new(), default)),
            "email_missing",
            404
        );
        await Fails(
            () => ana.Do(service => service.ReadDraft(new(RemoteId: "../r-1"), default)),
            "invalid_message"
        );
        await Fails(
            () => ana.Do(service => service.FindDrafts(new(Query: "holiday"), default)),
            "invalid_message"
        );
    }

    // ---- when the mailbox does not answer or the permission ends ----

    // The mailbox sends its own copy, so a change that it did not take must not look as if it had.
    [PlanningFact]
    public async Task AChangeThatTheMailboxRefusedIsNotSavedHere()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        app.Gmail.Refuse(Create, HttpStatusCode.TooManyRequests);
        var draft = await New(ana, Plan with { Attachments = [new("a.txt", Text: "one")] });
        Assert.Empty(mailbox.Drafts);
        Assert.Equal(1, await Stored(app, ana));
        // The next change puts it there.
        draft = await Edit(ana, draft.Id, new(1, "Second text.", To: ["first@example.test"]));
        Assert.Equal(("Second text.", "a.txt"), (mailbox.Waiting[0].Text, mailbox.Waiting[0].Files[0].Name));
        Assert.Equal(0, await Stored(app, ana));

        app.Gmail.Refuse(Change, HttpStatusCode.TooManyRequests);
        await Fails(() => Edit(ana, draft.Id, new(2, "Third text.")), "email_busy", 503);
        var shown = await Read(ana, draft.Id);
        Assert.Equal((2, "Second text."), (shown.Version, shown.Text));
        // The mailbox took the next one and nobody heard of it. What it has is shown, and that is what goes out.
        app.Gmail.Lose(Change);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Edit(ana, draft.Id, new(2, "Fourth text.", To: ["first@example.test"]))
        );
        Assert.Equal(("email_unavailable", 502), (error.Message, error.Status));
        shown = await Read(ana, draft.Id);
        Assert.Equal((3, "Fourth text."), (shown.Version, shown.Text));
        await Sends(ana, draft.Id, shown.Preview.Email!.Approval);
        Assert.Equal("Fourth text.", Assert.Single(mailbox.Sent).Text);
    }

    [PlanningFact]
    public async Task ADraftOfTheMailboxWaitsForThePermissionToChangeIt()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var draft = await New(ana, Plan);
        app.Connections.Connect(ana.Id, "google", MessageOwner.Address, false, mailbox.Token);
        app.Gmail.Forget();
        var shown = await Read(ana, draft.Id);
        Assert.Equal(("Draft text.", "draft_locked"), (shown.Text, shown.Preview.Email!.Problem));
        await Fails(() => Edit(ana, draft.Id, new(1, "More.")), "email_modify_denied");
        await Fails(() => Sends(ana, draft.Id), "email_modify_denied");
        await Fails(() => Delete(ana, draft.Id), "email_modify_denied");
        Assert.Empty(app.Gmail.Calls);
        // Without the account the copy here is all that can go.
        app.Connections.Disconnect(ana.Id, "google");
        Assert.True(await Delete(ana, draft.Id));
        Assert.Empty((await ana.Threads()).Items);
        Assert.Single(mailbox.Drafts);
        Assert.Empty(app.Gmail.Calls);
    }

    // ---- who may do what ----

    [PlanningFact]
    public async Task WhoeverMayOnlyDraftNeitherSendsNorReads()
    {
        await using var app = await Start(database);
        var ana = app.User();
        var mailbox = await ana.Mailbox();
        var mail = mailbox.Receives(Lee, "Private subject", "Could we review it?");
        await app.Look();
        var original = (await ana.Message(mail))!.Id;
        Task<T> Agent<T>(Func<IMessagesService, Task<T>> act, params string[] scopes) =>
            ana.Do(act, "Claude", scopes);
        var draft = await Agent(
            service => service.CreateDraft(new(new("Yes.", ReplyToId: original)), default),
            McpScopes.EmailWrite
        );
        // A draft that answers a message repeats its subject and its people.
        Assert.Null(draft.Preview);
        draft = await Agent(
            service =>
                service.UpdateDraft(
                    new(draft.Id),
                    new(new(1, "Yes, of course.", To: ["lee@example.test"])),
                    default
                ),
            McpScopes.EmailWrite
        );
        Assert.Equal((2, null), (draft.Version, draft.Preview));
        await Fails(
            () => Agent(service => service.SendDraft(new(draft.Id), new(), default), McpScopes.EmailWrite),
            "insufficient_scope",
            403
        );
        await Fails(
            () => Agent(service => service.DeleteDraft(new(draft.Id), default), McpScopes.EmailWrite),
            "insufficient_scope",
            403
        );
        await Fails(
            () =>
                Agent(service => service.Draft(draft.Id, default), McpScopes.EmailWrite, McpScopes.EmailSend),
            "insufficient_scope",
            403
        );
        await Fails(
            () =>
                Agent(
                    service => service.UpdateDraft(new(draft.Id), new(new(2, "No.")), default),
                    McpScopes.EmailRead,
                    McpScopes.SmsWrite
                ),
            "insufficient_scope",
            403
        );
        Assert.Empty(mailbox.Sent);
        var message = (await ana.Thread(draft.ThreadId)).Messages[^1];
        Assert.Equal(("Claude", MessageStates.Draft), (message.Agent, message.State));
        // A mix of both channels, or of none, is refused before anything is asked.
        await Fails(
            () =>
                ana.Do(service =>
                    service.CreateDraft(new(Plan, new(ConversationEntry.Task, "x", "Hi")), default)
                ),
            "invalid_message"
        );
        await Fails(() => ana.Do(service => service.CreateDraft(new(), default)), "invalid_message");
        await Fails(
            () =>
                ana.Do(service => service.UpdateDraft(new(draft.Id), new(Sms: new(2, "Hi", false)), default)),
            "invalid_message"
        );
        var bob = app.User();
        await Fails(() => Read(bob, draft.Id), "message_draft_missing", 404);
        await Fails(() => Sends(bob, draft.Id), "message_draft_missing", 404);
    }

    [PlanningFact]
    public async Task TheListOfDraftsHasALimit()
    {
        await using var app = await Start(database);
        var ana = app.User();
        await ana.Mailbox(manage: false);
        var draft = await New(ana, Plan);
        await app.Database.Maintain(
            $"""
            do $$ declare copy messages.messages; begin
                select * into copy from messages.messages where id = '{draft.Id:D}';
                for i in 1..499 loop
                    copy.id := gen_random_uuid();
                    insert into messages.messages values (copy.*);
                end loop;
            end $$;
            """
        );
        await Fails(() => New(ana, Plan), "message_draft_limit", 409);
        await Delete(ana, draft.Id);
        await New(ana, Plan);
    }
}
