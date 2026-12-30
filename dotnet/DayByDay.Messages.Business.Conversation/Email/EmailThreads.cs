using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email;

// One thread of a mailbox is one conversation. Nothing else joins two emails: not the subject, not the name of the writer and
// not a contact that two threads share. The caller holds the lock of the user and saves.
internal sealed class EmailThreads(MessageThreads threads, ILookupDigest digest, TimeProvider clock)
{
    // An email to many people makes no list of people out of them.
    private const int MaxPeople = 10;

    public static Task<ConversationEntry?> Find(
        MessagesDbContext db,
        Guid mailbox,
        string threadId,
        CancellationToken ct
    ) =>
        db.Conversations.SingleOrDefaultAsync(
            row => row.MailboxId == mailbox && row.ThreadId == threadId,
            ct
        );

    // ThreadId is null until the mailbox has the first message of it. Own says that nobody else is in it.
    public ConversationEntry Begin(
        MessagesDbContext db,
        UserKey key,
        Guid mailbox,
        string? threadId,
        string subject,
        ParticipantEntry? person,
        bool own,
        DateTimeOffset time
    )
    {
        var id = Guid.NewGuid();
        var now = clock.GetUtcNow();
        var thread = new ConversationEntry
        {
            Id = id,
            UserId = db.UserScope,
            Channel = MessageChannels.Email,
            Kind = own ? ConversationEntry.Personal : ConversationEntry.Guest,
            ParticipantId = own ? null : person?.Id,
            MailboxId = mailbox,
            ThreadId = threadId,
            Title = key.SealTitle(id, subject),
            Facts = "",
            State = ConversationEntry.Open,
            Version = 1,
            ExpiresUtc = time,
            LastUtc = time,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
        MessageThreads.Extend(thread, time);
        db.Conversations.Add(thread);
        return thread;
    }

    // A message came to the conversation, whoever wrote it. One that was over goes on.
    public void Touch(ConversationEntry thread, DateTimeOffset time)
    {
        thread.State = ConversationEntry.Open;
        thread.LastUtc = time > thread.LastUtc ? time : thread.LastUtc;
        thread.UpdatedUtc = clock.GetUtcNow();
        thread.Version++;
        MessageThreads.Extend(thread, time);
    }

    // An earlier message joined the conversation. Nothing begins again because of it.
    public void Earlier(ConversationEntry thread, DateTimeOffset time, bool byUser)
    {
        thread.LastUtc = time > thread.LastUtc ? time : thread.LastUtc;
        thread.IntroducedUtc ??= byUser ? time : null;
        thread.UpdatedUtc = clock.GetUtcNow();
        thread.Version++;
    }

    // The user wrote in the conversation. From then on it is about the present time of its task or event, which an answer can
    // confirm.
    public async Task Written(
        MessagesDbContext db,
        UserKey key,
        ConversationEntry thread,
        DateTimeOffset time,
        CancellationToken ct
    )
    {
        Touch(thread, time);
        thread.IntroducedUtc ??= time;
        if (await threads.About(db, thread, ct) is { } item)
        {
            await threads.Follow(db, key, thread, item, ct);
        }
    }

    // The person with this address, who joins the list when they are new. Capitals in an address make no difference. A name
    // that the user gave them stays.
    public async Task<ParticipantEntry> Person(
        MessagesDbContext db,
        UserKey key,
        string address,
        string name,
        CancellationToken ct
    )
    {
        var found = MessageDigests.Address(digest, address);
        var row = db.Participants.Local.FirstOrDefault(row => Is(row, found))
            ?? await db.Participants.SingleOrDefaultAsync(
                row => row.Channel == MessageChannels.Email && row.Digest == found && row.RemovedUtc == null,
                ct
            );
        var now = clock.GetUtcNow();
        if (row == null)
        {
            var id = Guid.NewGuid();
            row = new()
            {
                Id = id,
                UserId = db.UserScope,
                Channel = MessageChannels.Email,
                Name = key.SealName(id, name),
                Address = key.SealAddress(id, address),
                Digest = found,
                Language = WordingRules.English,
                Version = 1,
                CreatedUtc = now,
                UpdatedUtc = now,
            };
            db.Participants.Add(row);
        }
        else if (row.Name.Length == 0 && name.Length > 0)
        {
            row.Name = key.SealName(row.Id, name);
            row.UpdatedUtc = now;
            row.Version++;
        }
        return row;
    }

    public Task<ParticipantEntry?> Known(MessagesDbContext db, string address, CancellationToken ct)
    {
        var found = MessageDigests.Address(digest, address);
        return db.Participants.SingleOrDefaultAsync(
            row => row.Channel == MessageChannels.Email && row.Digest == found && row.RemovedUtc == null,
            ct
        );
    }

    private static bool Is(ParticipantEntry row, string digest) =>
        row is { Channel: MessageChannels.Email, RemovedUtc: null } && row.Digest == digest;

    // The people whom the user writes to, the first ones of To and Cc, with the names that the message calls them. Who gets a
    // hidden copy joins nothing.
    public async Task<List<ParticipantEntry>> People(
        MessagesDbContext db,
        UserKey key,
        EmailHeaders headers,
        IReadOnlyDictionary<string, string>? names,
        string own,
        CancellationToken ct
    )
    {
        var people = new List<ParticipantEntry>();
        foreach (
            var address in headers
                .To.Concat(headers.Cc)
                .Where(address => !address.Equals(own, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxPeople)
        )
        {
            people.Add(await Person(db, key, address, names?.GetValueOrDefault(address) ?? "", ct));
        }
        return people;
    }

    // Told is when the user wrote to these people, and null when they wrote themselves or a draft names them.
    public async Task Join(
        MessagesDbContext db,
        ConversationEntry thread,
        IReadOnlyCollection<ParticipantEntry> people,
        DateTimeOffset? told,
        CancellationToken ct
    )
    {
        if (people.Count == 0)
        {
            return;
        }
        thread.Kind = ConversationEntry.Guest;
        var ids = people.Select(person => person.Id).ToArray();
        await db
            .Members.Where(row => row.ConversationId == thread.Id && ids.Contains(row.ParticipantId))
            .LoadAsync(ct);
        foreach (var id in ids)
        {
            var member = db.Members.Local.SingleOrDefault(row =>
                row.ConversationId == thread.Id && row.ParticipantId == id
            );
            if (member == null)
            {
                member = new()
                {
                    ConversationId = thread.Id,
                    ParticipantId = id,
                    UserId = db.UserScope,
                    CreatedUtc = clock.GetUtcNow(),
                };
                db.Members.Add(member);
            }
            if (told != null && !(member.ToldUtc >= told))
            {
                member.ToldUtc = told;
            }
        }
    }
}
