using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Queries.FindRepeatedEvent;
using DayByDay.Messages.Business.Conversation.Email.Queries.FindRepeatedTask;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email;

// Email in the shared steps. The mailbox says who wrote a message: what was sent from it is the user's own, and everything
// else comes from outside, whatever its From says. A thread of the mailbox is a conversation, so a message always stays in
// its thread, also when it is about another one.
// Only the words that somebody wrote now can do something. What they quote is context.
internal sealed class EmailChannel(
    Mailboxes mailboxes,
    EmailThreads threads,
    EmailRows rows,
    EmailOutbox outbox,
    Matters matters,
    MessagePreferences preferences,
    PlannerItems items,
    Outcomes outcomes,
    ISender sender,
    TimeProvider clock
) : IMessageChannel
{
    private const string DefaultList = "@default";
    private const int MaxHeader = 320;
    private const int MaxSubject = 250;
    private const int MaxRecipients = 500;

    // What the mailbox said about the message of each receipt that this scope works on. Null once it is gone.
    private readonly Dictionary<Guid, (EmailItem Item, EmailContent Content)?> fetched = [];

    public string Id => MessageChannels.Email;

    // An email reminder goes only to somebody who asked for it, and says what an answer does.
    public bool ActionsOn => true;

    public bool Frequent => true;

    // The message is read before anything is locked. A mailbox that cannot be reached now is tried again later.
    public async Task Prepare(MessagesDbContext db, ReceiptEntry receipt, CancellationToken ct)
    {
        fetched[receipt.Id] = await Fetch(receipt.MailboxId!.Value, receipt.ExternalId, ct);
    }

    private async Task<(EmailItem Item, EmailContent Content)?> Fetch(
        Guid mailbox,
        string id,
        CancellationToken ct
    )
    {
        var session = await mailboxes.Open(mailbox, ct) ?? throw new ApiErrorException("email_disconnected");
        var reader = session.Use<IEmailReader>();
        try
        {
            var item = await reader.Get(session.Token, id, ct);
            return (item, EmailReading.Read(reader, item));
        }
        catch (ApiErrorException error) when (error.Message == "email_missing")
        {
            return null;
        }
    }

    public async Task<string?> ReplayProblem(MessagesDbContext db, ReplayRun replay, CancellationToken ct)
    {
        var mailbox = await db
            .Mailboxes.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == replay.AccountId, ct);
        if (mailbox == null || mailbox.DisconnectedUtc != null || mailboxes.Find(mailbox.Id) == null)
        {
            return "disconnected";
        }
        var allows = await preferences.For(db, mailbox, ct);
        replay.Configure(allows);
        if (mailbox.KeptUtc == null && !allows.Wants(MessageOperations.Sorting))
        {
            return allows.Problem(MessageOperations.Sorting) ?? "not_kept";
        }
        var from = fetched.GetValueOrDefault(replay.Receipt!.Id)?.Content.From;
        return from != null && (await threads.Known(db, from, ct))?.BlockedUtc != null
            ? EmailReasons.Blocked
            : null;
    }

    public async Task<Letter?> Take(
        MessagesDbContext db,
        ReceiptEntry receipt,
        UserKey key,
        CancellationToken ct,
        ReplayRun? replay
    )
    {
        if (fetched.GetValueOrDefault(receipt.Id) is not var (item, content))
        {
            return End(receipt, EmailReasons.Missing);
        }
        var mailbox = await db.Mailboxes.SingleAsync(row => row.Id == receipt.MailboxId, ct);
        if (replay != null)
        {
            replay.Verified = content.Verified;
            if (item.Id != receipt.ExternalId)
            {
                return replay.Skip("changed");
            }
            if (await ReplayProblem(db, replay, ct) is { } problem)
            {
                return replay.Skip(problem);
            }
        }
        if (IntakeRules.Left(content) is { } left)
        {
            return End(receipt, left);
        }
        var known = await Known(db, mailbox, item, content, ct);
        MessageEntry? saved = null;
        if (known != null)
        {
            if (replay == null)
            {
                return await Settle(db, receipt, key, known, item, content, ct);
            }
            replay.Kept = known.Kept;
            replay.Intake.Duplicate = EmailReasons.Known;
            saved = await db.Messages.SingleAsync(row => row.Id == known.Id, ct);
            if (saved.Direction != MessageEntry.In)
            {
                return replay.Skip(
                    saved.Source == EmailRows.Mailbox ? EmailReasons.Written : EmailReasons.SentCopy
                );
            }
            if (!replay.Existing || saved.ReceiptId != receipt.Id || saved.Id != replay.MessageId)
            {
                return replay.Skip(saved.ReceiptId == null ? EmailReasons.Earlier : EmailReasons.Known);
            }
            if (
                known.ExternalId != item.Id
                || known.ThreadId != item.ThreadId
                || known.HeaderDigest != rows.Header(content.Headers.Id)
                || known.Nature != content.Nature
                || known.Kept
                    && known.SenderDigest != (content.From == null ? null : rows.Address(content.From))
                || (saved.Leg == MessageEntry.Owner) != content.Has(EmailRows.Sent)
            )
            {
                return replay.Skip("changed");
            }
        }
        var thread = await EmailThreads.Find(db, mailbox.Id, item.ThreadId, ct);
        if (replay != null)
        {
            replay.ExistingConversation = thread != null;
            if (saved == null && replay.NewReceipt)
            {
                var since = mailbox.KeptUtc
                    ?? (await MessagePreferences.Scopes(db, Id, mailbox.Id, ct)).Account?.AllowedUtc;
                if (
                    since == null
                    || content.Utc == null
                    || content.Utc.Value.ToUnixTimeMilliseconds() < since.Value.ToUnixTimeMilliseconds()
                )
                {
                    return replay.Skip(EmailReasons.Earlier);
                }
            }
        }
        if (content.Has(EmailRows.Sent))
        {
            if (saved != null)
            {
                return
                    mailbox.KeptUtc != null
                    && content.Nature == EmailEntry.Person
                    && IntakeRules.IsToSelf(content.Headers, mailbox.Address)
                    && (await Reminder(db, mailbox, content, ct))?.Id == saved.ConversationId
                    ? await Open(db, receipt, saved, key, ct)
                    : replay!.Skip("changed");
            }
            return await Own(db, receipt, key, mailbox, thread, item, content, ct, replay);
        }
        if (content.From == mailbox.Address)
        {
            return End(receipt, EmailReasons.OwnAddress);
        }
        var writer = content.From == null ? null : await threads.Known(db, content.From, ct);
        if (writer?.BlockedUtc != null)
        {
            return End(receipt, EmailReasons.Blocked);
        }
        // An answer in a conversation belongs to it wherever a filter of the mailbox puts it.
        if (thread == null && IntakeRules.InCategory(content))
        {
            return End(receipt, EmailReasons.Category);
        }
        if (thread == null && !content.Has(EmailRows.Inbox))
        {
            return End(receipt, EmailReasons.NotInbox);
        }
        if (replay != null)
        {
            if (saved != null)
            {
                if (content.Nature != EmailEntry.Person)
                {
                    return replay.Skip(content.Delayed ? EmailReasons.Delayed : content.Nature);
                }
                return
                    saved.ConversationId == thread?.Id
                    && (saved.ParticipantId == null || saved.ParticipantId == writer?.Id)
                    ? await Open(db, receipt, saved, key, ct)
                    : replay.Skip("changed");
            }
            // An old receipt without a saved message (including one the user removed) must never be imported again.
            if (!replay.NewReceipt)
            {
                return replay.Skip(receipt.Outcome ?? EmailReasons.Known);
            }
            replay.Kept = mailbox.KeptUtc != null;
        }
        return await Arrived(db, receipt, key, mailbox, thread, item, content, replay, ct);
    }

    private Letter? End(ReceiptEntry receipt, string reason)
    {
        Letters.Finish(receipt, reason, clock.GetUtcNow());
        return null;
    }

    // An email that is here already: read before, or sent by DayByDay, which put its own ID in it.
    private static Task<EmailEntry?> Known(
        MessagesDbContext db,
        MailboxEntry mailbox,
        EmailItem item,
        EmailContent content,
        CancellationToken ct
    ) =>
        db.Emails.FirstOrDefaultAsync(
            row =>
                row.MailboxId == mailbox.Id
                && (
                    row.ExternalId == item.Id
                    // A draft that somebody finished with another program has another ID there.
                    || (
                        content.Reference != null
                        && row.Id == content.Reference
                        && (row.ExternalId == null || row.DraftId != null)
                    )
                ),
            ct
        );

    // The copy in the mailbox is what was sent, so its IDs count from now on and nothing is added.
    private async Task<Letter?> Settle(
        MessagesDbContext db,
        ReceiptEntry receipt,
        UserKey key,
        EmailEntry known,
        EmailItem item,
        EmailContent content,
        CancellationToken ct
    )
    {
        if (!content.Has(EmailRows.Sent))
        {
            return End(receipt, EmailReasons.Known);
        }
        await outbox.Found(db, key, known, item, content, ct);
        return End(receipt, EmailReasons.SentCopy);
    }

    // What was sent from the mailbox itself. An answer to a reminder is the user speaking to DayByDay. Everything else that
    // they wrote with another program is part of its conversation.
    private async Task<Letter?> Own(
        MessagesDbContext db,
        ReceiptEntry receipt,
        UserKey key,
        MailboxEntry mailbox,
        ConversationEntry? thread,
        EmailItem item,
        EmailContent content,
        CancellationToken ct,
        ReplayRun? replay
    )
    {
        var time = content.Utc ?? receipt.CreatedUtc;
        var alone = IntakeRules.IsToSelf(content.Headers, mailbox.Address);
        // What another person gets as well is meant for them, and a program that answers everything says nothing.
        var speaks = alone && content.Nature == EmailEntry.Person;
        var reminder = speaks ? await Reminder(db, mailbox, content, ct) : null;
        if (replay != null)
        {
            if (!replay.NewReceipt || reminder == null || mailbox.KeptUtc == null)
            {
                return replay.Skip(EmailReasons.Written);
            }
            replay.Kept = true;
        }
        if (reminder != null)
        {
            var written = Message(receipt, MessageEntry.In, MessageEntry.Owner, time);
            rows.Add(db, key, mailbox, item.Id, item.ThreadId, content, true, reminder, null, written);
            threads.Touch(reminder, time);
            return Letter(receipt, written, key, content.Text, owner: true, null, content.From);
        }
        if (mailbox.KeptUtc == null)
        {
            return End(receipt, EmailReasons.Written);
        }
        var people = await threads.People(db, key, content.Headers, content.Names, mailbox.Address, ct);
        thread ??= threads.Begin(
            db,
            key,
            mailbox.Id,
            item.ThreadId,
            content.Headers.Subject,
            people.FirstOrDefault(),
            alone,
            time
        );
        var message = Message(receipt, MessageEntry.Out, Leg(alone), time);
        message.Kind = MessageEntry.Text;
        message.State = MessageStates.Sent;
        rows.Add(
            db,
            key,
            mailbox,
            item.Id,
            item.ThreadId,
            content,
            true,
            thread,
            people.FirstOrDefault(),
            message
        );
        await threads.Join(db, thread, people, time, ct);
        await threads.Written(db, key, thread, time, ct);
        return End(receipt, EmailReasons.Written);
    }

    private static string Leg(bool own) => own ? MessageEntry.Owner : MessageEntry.Participant;

    // The conversation of the reminder that an email of the user answers. The thread alone does not say it, because anybody
    // can write into a thread.
    private async Task<ConversationEntry?> Reminder(
        MessagesDbContext db,
        MailboxEntry mailbox,
        EmailContent content,
        CancellationToken ct
    )
    {
        var answers = content.Answers.Select(rows.Header).ToArray();
        return answers.Length == 0
            ? null
            : await db
                .Emails.Where(row => row.MailboxId == mailbox.Id && answers.Contains(row.HeaderDigest))
                .Join(
                    db.Messages.Where(row =>
                        row.Direction == MessageEntry.Out && row.Kind == MessageEntry.Reminder
                    ),
                    email => email.Id,
                    message => message.Id,
                    (_, message) => message
                )
                .OrderByDescending(row => row.CreatedUtc)
                .Join(
                    db.Conversations,
                    message => message.ConversationId,
                    thread => thread.Id,
                    (_, thread) => thread
                )
                .FirstOrDefaultAsync(ct);
    }

    // What came from outside.
    private async Task<Letter?> Arrived(
        MessagesDbContext db,
        ReceiptEntry receipt,
        UserKey key,
        MailboxEntry mailbox,
        ConversationEntry? thread,
        EmailItem item,
        EmailContent content,
        ReplayRun? replay,
        CancellationToken ct
    )
    {
        var kept = mailbox.KeptUtc != null;
        var person = content.Nature == EmailEntry.Person;
        if (!kept && !person)
        {
            return End(receipt, content.Nature);
        }
        var time = content.Utc ?? receipt.CreatedUtc;
        // A system that writes joins no list of people.
        var participant =
            kept && person && content.From != null
                ? await threads.Person(db, key, content.From, content.Name, ct)
                : null;
        thread ??= threads.Begin(
            db,
            key,
            mailbox.Id,
            item.ThreadId,
            kept ? content.Headers.Subject : "",
            participant,
            own: false,
            time
        );
        var message = Message(receipt, MessageEntry.In, MessageEntry.Participant, time);
        rows.Add(db, key, mailbox, item.Id, item.ThreadId, content, kept, thread, participant, message);
        threads.Touch(thread, time);
        if (participant != null)
        {
            await threads.Join(db, thread, [participant], told: null, ct);
        }
        if (person)
        {
            return Letter(receipt, message, key, content.Text, owner: false, participant, content.From);
        }
        // Nobody wrote it to the user, so it is there to read and nothing else happens.
        message.Kind = MessageEntry.Answer;
        if (content.Nature == EmailEntry.Bounce)
        {
            await Returned(db, mailbox, content, ct);
            message.Reason = content.Delayed ? EmailReasons.Delayed : EmailEntry.Bounce;
            message.NeedsReview = !content.Delayed;
            thread.NeedsReview |= !content.Delayed;
            if (replay == null)
            {
                thread.Unread++;
            }
        }
        await outcomes.Set(
            db,
            message,
            MessageStages.Intake,
            MessageResults.Skipped,
            OutcomeEntry.Rule,
            content.Nature,
            null,
            ct
        );
        return End(receipt, content.Nature);
    }

    // A server gave a message back, or says that it takes longer. With several recipients the others may have it.
    private async Task Returned(
        MessagesDbContext db,
        MailboxEntry mailbox,
        EmailContent content,
        CancellationToken ct
    )
    {
        var answers = content.Answers.Select(rows.Header).ToArray();
        var original = await db
            .Emails.Where(row => row.MailboxId == mailbox.Id && answers.Contains(row.HeaderDigest))
            .Join(
                db.Messages.Where(row => row.Direction == MessageEntry.Out),
                email => email.Id,
                message => message.Id,
                (_, message) => message
            )
            .OrderByDescending(row => row.CreatedUtc)
            .FirstOrDefaultAsync(ct);
        if (original == null)
        {
            return;
        }
        original.UpdatedUtc = clock.GetUtcNow();
        original.Version++;
        if (content.Delayed)
        {
            original.Reason = EmailReasons.Delayed;
            return;
        }
        var recipients = await db.Members.CountAsync(
            row => row.ConversationId == original.ConversationId,
            ct
        );
        original.State = recipients > 1 ? original.State : MessageStates.Failed;
        original.Reason = EmailEntry.Bounce;
        original.NeedsReview = true;
    }

    private MessageEntry Message(ReceiptEntry receipt, string direction, string leg, DateTimeOffset time) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = receipt.UserId!.Value,
            Channel = MessageChannels.Email,
            ReceiptId = receipt.Id,
            Direction = direction,
            Leg = leg,
            Kind = MessageEntry.Unmatched,
            Body = "",
            State = MessageStates.Received,
            Currency = "",
            Source = EmailRows.Mailbox,
            Version = 1,
            CreatedUtc = time,
            UpdatedUtc = clock.GetUtcNow(),
        };

    // Its files stay where they are and keep no message from being understood.
    private static Letter Letter(
        ReceiptEntry receipt,
        MessageEntry message,
        UserKey key,
        string text,
        bool owner,
        ParticipantEntry? participant,
        string? from
    ) => new(receipt, message, key, WrittenRules.Split(text).New, 0, owner, participant, from);

    public async Task<Letter> Open(
        MessagesDbContext db,
        ReceiptEntry receipt,
        MessageEntry message,
        UserKey key,
        CancellationToken ct
    ) =>
        Letter(
            receipt,
            message,
            key,
            message.Body.Length > 0
                ? key.OpenBody(message.Id, message.Body)
                : fetched.GetValueOrDefault(receipt.Id)?.Content.Text ?? "",
            message.Leg == MessageEntry.Owner,
            await db.Participants.SingleOrDefaultAsync(row => row.Id == message.ParticipantId, ct),
            fetched.GetValueOrDefault(receipt.Id)?.Content.From
        );

    public async Task<Found> Find(MessagesDbContext db, Letter letter, CancellationToken ct)
    {
        var mailbox = await Mailbox(db, letter.Message, ct);
        var allows = await preferences.For(db, mailbox, ct);
        var zone = allows.Local;
        var sent = await Sent(db, letter, ct);
        return new(
            letter.Owner,
            true,
            allows,
            zone,
            await matters.Open(
                db,
                letter.Key,
                sent,
                letter.Owner,
                zone,
                ct,
                reminded: letter.Owner ? letter.Message.ConversationId : null
            ),
            Verified: letter.Owner
                || (
                    letter.Replay?.Verified != false
                    && await db.Emails.AnyAsync(row => row.Id == letter.Message.Id && row.Verified, ct)
                )
        );
    }

    public async Task<PreferenceRules.Effective> Choices(
        MessagesDbContext db,
        Letter letter,
        CancellationToken ct
    ) => await preferences.For(db, await Mailbox(db, letter.Message, ct), ct);

    private static Task<MailboxEntry> Mailbox(
        MessagesDbContext db,
        MessageEntry message,
        CancellationToken ct
    ) =>
        db.Mailboxes.SingleAsync(
            row => db.Emails.Any(email => email.Id == message.Id && email.MailboxId == row.Id),
            ct
        );

    // When the user last wrote in each conversation that the message can be about. An answer to a reminder is about that
    // one, or about a person of the same task or event. A person's message is about the thread it is in, or about another
    // one, when the user wrote to them there from the same mailbox. Somebody who came without that answers nobody.
    private static async Task<Dictionary<Guid, (DateTimeOffset Utc, DateTimeOffset CreatedUtc)>> Sent(
        MessagesDbContext db,
        Letter letter,
        CancellationToken ct
    )
    {
        var home = await db.Conversations.SingleAsync(row => row.Id == letter.Message.ConversationId, ct);
        var threads = db.Conversations.Where(row => row.MailboxId == home.MailboxId);
        threads = letter.Owner
            ? threads.Where(row =>
                row.Id == home.Id
                || (
                    row.Kind == ConversationEntry.Guest
                    && home.ItemId != null
                    && (
                        (row.ItemKind == home.ItemKind && row.ItemId == home.ItemId)
                        || db.Links.Any(link =>
                            link.ConversationId == row.Id
                            && link.ItemKind == home.ItemKind
                            && link.ItemId == home.ItemId
                        )
                    )
                )
            )
            : threads.Where(row =>
                letter.Participant != null
                && db.Members.Any(member =>
                    member.ConversationId == row.Id
                    && member.ParticipantId == letter.Participant.Id
                    && member.ToldUtc != null
                )
            );
        return await db
            .Messages.Where(message =>
                message.Direction == MessageEntry.Out
                && (letter.Replay == null || message.CreatedUtc <= letter.Receipt.CreatedUtc)
                && (letter.Owner || message.Leg == MessageEntry.Participant)
                && threads.Any(row => row.Id == message.ConversationId)
                && (
                    message.State == MessageStates.Pending
                    || message.State == MessageStates.Accepted
                    || message.State == MessageStates.Sent
                    || message.State == MessageStates.Delivered
                    || message.State == MessageStates.Unknown
                    // Whoever answers it got it after all.
                    || message.Reason == EmailEntry.Bounce
                )
            )
            .GroupBy(message => message.ConversationId!.Value)
            .Select(group => new
            {
                group.Key,
                // The thread itself comes first, whatever was sent elsewhere since.
                Utc = group.Max(row => row.AcceptedUtc ?? row.CreatedUtc),
                CreatedUtc = group.Max(row => row.CreatedUtc),
            })
            .ToDictionaryAsync(
                row => row.Key,
                row => (row.Key == home.Id ? letter.Message.CreatedUtc : row.Utc, row.CreatedUtc),
                ct
            );
    }

    public async Task<(Access? Access, string? Problem)> Allowed(
        MessagesDbContext db,
        Letter letter,
        CancellationToken ct
    )
    {
        var mailbox = await Mailbox(db, letter.Message, ct);
        return mailboxes.Find(mailbox.Id) == null
            ? (null, "account_changed")
            : (new EmailAccess(mailbox, (await preferences.For(db, mailbox, ct)).Local), null);
    }

    public async Task<(ConversationEntry? Thread, ParticipantEntry? Participant, string? Problem)> Begin(
        MessagesDbContext db,
        Letter letter,
        CancellationToken ct
    ) =>
        (
            await db.Conversations.SingleAsync(row => row.Id == letter.Message.ConversationId, ct),
            letter.Participant,
            null
        );

    // A note stays with the reminder that it answers.
    public Task<ConversationEntry> Notes(
        MessagesDbContext db,
        Letter letter,
        Access access,
        CancellationToken ct
    ) => db.Conversations.SingleAsync(row => row.Id == letter.Message.ConversationId, ct);

    // Mail that is about a task or an event is worth a look. Any other one is only unread.
    public Task<bool> Expected(
        MessagesDbContext db,
        Letter letter,
        ConversationEntry? thread,
        CancellationToken ct
    ) =>
        db.Conversations.AnyAsync(row => row.Id == letter.Message.ConversationId && row.ItemKind != null, ct);

    // The program of the mailbox tells the user about new mail, and an answer of DayByDay would only be one more message.
    public Task Announce(
        MessagesDbContext db,
        Letter letter,
        ConversationEntry thread,
        ParticipantEntry participant,
        bool confirmed,
        CancellationToken ct
    ) => Task.CompletedTask;

    public Task Answer(
        MessagesDbContext db,
        UserKey key,
        Guid receipt,
        ConversationEntry? thread,
        Func<bool, bool, string> words,
        CancellationToken ct
    ) => Task.CompletedTask;

    public Task<string?> Relay(
        MessagesDbContext db,
        Letter letter,
        Access access,
        ConversationEntry thread,
        PlannerItem? item,
        ParticipantEntry participant,
        string words,
        CancellationToken ct
    ) =>
        outbox.Relay(
            db,
            letter.Key,
            ((EmailAccess)access).Mailbox,
            thread,
            participant,
            words,
            $"reply:{letter.Receipt.Id:N}",
            ct
        );

    public ReminderRules.Settings? Reminder(Access access, ReminderEntry reminder) =>
        EmailReminderWay.For(access.Zone).Before(reminder.LeadMinutes);

    // Mail of a system never reaches OpenAI, and neither does a code in any other mail. The user's own words are sorted when
    // they answered a reminder with something new.
    public async Task<(SortJob? Job, string? Problem)> Sort(
        MessagesDbContext db,
        MessageEntry message,
        UserKey key,
        CancellationToken ct
    )
    {
        var email = await db.Emails.AsNoTracking().SingleAsync(row => row.Id == message.Id, ct);
        var mailbox = await db.Mailboxes.AsNoTracking().SingleAsync(row => row.Id == email.MailboxId, ct);
        if (email.Nature != EmailEntry.Person)
        {
            return (null, email.Nature);
        }
        var known = message.ReceiptId is { } receipt ? fetched.GetValueOrDefault(receipt) : null;
        if (!email.Kept && known == null)
        {
            // The process stopped after it was read, and nothing of its content is saved here.
            known = await Fetch(mailbox.Id, email.ExternalId!, ct);
            if (known == null)
            {
                return (null, EmailReasons.Missing);
            }
        }
        var headers = email.Kept ? key.Open(email) : known!.Value.Content.Headers;
        var text = email.Kept ? key.OpenBody(message.Id, message.Body) : known!.Value.Content.Text;
        string Safe(string words) => CodeRules.Safe(MessageChannels.Email, words);
        // The names are not saved, so they are missing when this goes on after the process stopped.
        var names = known?.Content.Names;
        string Named(string address) =>
            names?.GetValueOrDefault(address) is { } name ? $"{name} <{address}>" : address;
        var parts = WrittenRules.Split(text);
        if (!parts.CanSort)
        {
            return (null, "no_words");
        }
        var allows = await preferences.For(db, mailbox, ct);
        var provider = mailboxes.Find(mailbox.Id)?.Provider;
        var link = provider?.WebLink(mailbox.Address, email.ThreadId!);
        var job = new SortJob(
            Safe(parts.New),
            message.Leg == MessageEntry.Owner ? null : EmailMime.Address(headers.Sender) ?? "",
            message.Leg == MessageEntry.Owner ? null
                : EmailMime.Address(headers.Sender) is { } from ? rows.Address(from)
                : "unknown",
            allows,
            allows.Local,
            allows.TaskListId ?? DefaultList,
            provider?.Source ?? mailbox.Provider,
            headers.Id.Length > 0 ? headers.Id : email.ExternalId!,
            link,
            known is var (item, _) ? EmailMime.MeetingLink(item.Payload) : MeetingLinks.Find(text)
        )
        {
            Thread = email.ThreadId,
            Mail = new(
                EmailTriage.Clean(headers.Sender, MaxHeader),
                EmailTriage.Clean(string.Join(", ", headers.ReplyTo.Select(Named)), MaxHeader),
                EmailTriage.Clean(string.Join(", ", headers.To.Select(Named)), MaxRecipients),
                EmailTriage.Clean(Safe(headers.Subject), MaxSubject),
                Safe(parts.Earlier)
            ),
        };
        return (job, null);
    }

    public OpenAiPrompt SortPrompt(
        SortJob job,
        IReadOnlyList<PlannerItem> entries,
        IReadOnlySet<(string Kind, string Id)> own,
        IReadOnlyList<MatterRules.Line> said,
        DateTimeOffset sent
    ) => EmailTriage.Prompt(job, entries, own, said, sent, clock.GetUtcNow());

    public SortingRules.Decision ParseSort(string answer, int entries, DateOnly today) =>
        EmailTriage.Parse(answer, entries, today);

    public string Describe(SortJob job, SortingRules.Decision decision) =>
        EmailTriage.Description(job, decision);

    // A reminder, an answer or an invitation is a new message about the same thing, and the calendar also holds what the
    // provider added by itself.
    public async Task<PlannerItem?> Repeated(
        SortJob job,
        SortingRules.Decision decision,
        CancellationToken ct
    )
    {
        if (decision.Kind == SortingRules.Event)
        {
            var slot = SortingRules.Slot(decision, job.Zone);
            var id = await sender.Send(
                new FindRepeatedEventQuery(
                    decision.Title,
                    decision.Date!.Value,
                    slot?.Start,
                    job.Zone.Id,
                    job.Link
                ),
                ct
            );
            return id == null ? null : await items.Find(ConversationEntry.Event, id, ct);
        }
        var today = EmailTriage.Today(clock.GetUtcNow(), job.Zone);
        var task = await sender.Send(
            new FindRepeatedTaskQuery(
                decision.Title,
                decision.Date,
                today,
                job.Mail!.From,
                job.Thread!,
                job.Link
            ),
            ct
        );
        return task == null ? null : await items.Find(ConversationEntry.Task, task, ct);
    }
}
