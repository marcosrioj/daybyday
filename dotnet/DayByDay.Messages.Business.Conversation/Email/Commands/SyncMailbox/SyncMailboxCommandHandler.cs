using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.SyncMailbox;

// Reads the provider's record of changes, not the mailbox. New messages wait as receipts, which are saved together with the new
// position, so none is lost between the two and none is read twice. What a message means is decided afterwards, one at a time.
// Nothing is read unless the user agreed that new mail is saved here, or turned its sorting on. Reading starts where the
// mailbox is at that moment.
internal sealed class SyncMailboxCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    MessagePreferences preferences,
    ILogger<SyncMailboxCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<SyncMailboxCommand, bool>
{
    private static readonly TimeSpan Claim = TimeSpan.FromMinutes(2);

    // The provider reports new mail by itself while it is watched, so the regular look only finds what it did not report.
    private static readonly TimeSpan Watched = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Alone = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Away = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RenewWithin = TimeSpan.FromDays(3);

    // Labels under which a new message is nothing that arrived.
    private static readonly string[] Left = [EmailRows.Draft, EmailRows.Spam, EmailRows.Trash];

    public async Task<bool> Handle(SyncMailboxCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var now = clock.GetUtcNow();
        if (
            await db
                .Mailboxes.Where(row => row.Id == command.MailboxId && row.CheckUtc <= now)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.CheckUtc, now + Claim), ct) == 0
        )
        {
            return false;
        }
        var mailbox = await db.Mailboxes.AsNoTracking().SingleAsync(row => row.Id == command.MailboxId, ct);
        try
        {
            await Look(db, mailbox, now, ct);
            return true;
        }
        catch (ApiErrorException error)
        {
            // The position stays, so the next look finds everything.
            logger.LogWarning("A mailbox was not read ({Reason}).", error.Message);
            await Save(
                db,
                mailbox.Id,
                row =>
                {
                    row.Error = error.Message;
                    row.CheckUtc = now + Away;
                    if (error.Message is "provider_reconnect" or "email_disconnected")
                    {
                        row.DisconnectedUtc ??= now;
                    }
                },
                ct
            );
            return false;
        }
    }

    private async Task Look(
        MessagesDbContext db,
        MailboxEntry mailbox,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var session = await mailboxes.Open(mailbox.Id, ct)
            ?? throw new ApiErrorException("email_disconnected");
        if (session.Provider is not IEmailFeed feed)
        {
            await Save(db, mailbox.Id, row => row.CheckUtc = null, ct);
            return;
        }
        if (
            mailbox.KeptUtc == null
            && !(await preferences.For(db, mailbox, ct)).Wants(MessageOperations.Sorting)
        )
        {
            await Stop(db, mailbox, session, ct);
            return;
        }
        // What arrives is saved encrypted. Until the user has a key the position stays, so nothing is missed.
        await store.Key(ct);
        var position = mailbox.Position;
        EmailChanges? changes = null;
        var gap = false;
        if (position != null)
        {
            changes = await feed.Changes(session.Token, position, ct);
            gap = changes == null;
        }
        position = changes?.Position ?? await feed.Latest(session.Token, ct);
        // What is in the mailbox at the first look is earlier mail. After a gap the look is a first one again.
        var looked = changes == null ? clock.GetUtcNow() : now;
        var watched = await Watch(mailbox, session, now, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var arrived = changes == null ? 0 : await Apply(db, mailbox, changes.Items, now, ct);
        if (gap && mailbox.KeptUtc != null)
        {
            await Fill(db, mailbox, now, ct);
        }
        var row = await db.Mailboxes.SingleAsync(row => row.Id == mailbox.Id, ct);
        row.Position = position;
        row.WatchedUntilUtc = watched;
        row.DisconnectedUtc = null;
        // While a part waits, the mailbox is only known up to the look before. A gap is filled from there.
        row.CheckedUtc = changes is { More: true } ? row.CheckedUtc : looked;
        row.Error = gap ? "history_expired" : null;
        // Somebody can have asked for another look while this one read.
        row.CheckUtc =
            changes is { More: true } || (row.CheckUtc is { } asked && asked < now + Claim)
                ? now
                : now + (watched > now ? Watched : Alone);
        if (arrived > 0)
        {
            (row.Checked, row.Skipped, row.Ignored, row.Created, row.Failed) = (arrived, 0, 0, 0, 0);
        }
        row.UpdatedUtc = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // Until when the provider reports new mail. Without that the regular look still finds everything.
    private async Task<DateTimeOffset?> Watch(
        MailboxEntry mailbox,
        EmailSession session,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        if (
            session.Provider is not IEmailWatch { CanWatch: true } watch
            || mailbox.WatchedUntilUtc > now + RenewWithin
        )
        {
            return mailbox.WatchedUntilUtc;
        }
        try
        {
            return (await watch.StartWatch(session.Token, ct)).ExpiresUtc;
        }
        catch (ApiErrorException error)
        {
            logger.LogWarning("The reports of new mail were not renewed ({Reason}).", error.Message);
            return mailbox.WatchedUntilUtc;
        }
    }

    private async Task Stop(
        MessagesDbContext db,
        MailboxEntry mailbox,
        EmailSession session,
        CancellationToken ct
    )
    {
        if (mailbox.WatchedUntilUtc != null && session.Provider is IEmailWatch watch)
        {
            await watch.StopWatch(session.Token, ct);
        }
        await Save(
            db,
            mailbox.Id,
            row =>
            {
                row.WatchedUntilUtc = null;
                row.Position = null;
                row.CheckUtc = null;
                row.Error = null;
                row.DisconnectedUtc = null;
            },
            ct
        );
    }

    // How many new messages wait now.
    private static async Task<int> Apply(
        MessagesDbContext db,
        MailboxEntry mailbox,
        EmailChange[] changes,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var ids = changes.Select(change => change.Id).Distinct().ToArray();
        var known = await db
            .Emails.Where(row => row.MailboxId == mailbox.Id && ids.Contains(row.ExternalId!))
            .ToDictionaryAsync(row => row.ExternalId!, ct);
        var account = mailbox.Id.ToString("N");
        var seen = await db
            .Receipts.Where(row =>
                row.Provider == mailbox.Provider && row.Account == account && ids.Contains(row.ExternalId)
            )
            .Select(row => row.ExternalId)
            .ToHashSetAsync(ct);
        var arrived = new List<string>();
        foreach (var change in changes)
        {
            var row = known.GetValueOrDefault(change.Id);
            switch (change.Kind)
            {
                // A message that somebody takes out of Spam arrives as well.
                case EmailChange.Arrived when !change.Labels.Any(Left.Contains):
                case EmailChange.Labelled when row == null && change.Labels.Contains(EmailRows.Inbox):
                    if (row == null && !arrived.Contains(change.Id) && !seen.Contains(change.Id))
                    {
                        arrived.Add(change.Id);
                    }
                    break;
                case EmailChange.Labelled when row != null:
                    EmailRows.Mark(row, change.Labels, added: true, now);
                    break;
                case EmailChange.Unlabelled when row != null:
                    EmailRows.Mark(row, change.Labels, added: false, now);
                    break;
                case EmailChange.Gone:
                    arrived.Remove(change.Id);
                    if (row is { DraftId: null })
                    {
                        row.MissingUtc = now;
                    }
                    break;
            }
        }
        for (var index = 0; index < arrived.Count; index++)
        {
            db.Receipts.Add(
                new()
                {
                    Id = Guid.CreateVersion7(),
                    UserId = db.UserScope,
                    Channel = MessageChannels.Email,
                    MailboxId = mailbox.Id,
                    Provider = mailbox.Provider,
                    Account = account,
                    ExternalId = arrived[index],
                    Sender = "",
                    State = ReceiptEntry.Waiting,
                    NextAttemptUtc = now,
                    // They are read in the order in which they arrived, because one can answer another.
                    CreatedUtc = now.AddMicroseconds(index),
                }
            );
        }
        await db.SaveChangesAsync(ct);
        return arrived.Count;
    }

    // The provider forgot what changed since the last look. The messages of that time are read as earlier mail, so they are
    // here and do nothing.
    private static async Task Fill(
        MessagesDbContext db,
        MailboxEntry mailbox,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var since = mailbox.CheckedUtc ?? mailbox.KeptUtc!.Value;
        var active = await db.Imports.SingleOrDefaultAsync(
            row =>
                row.MailboxId == mailbox.Id
                && (row.State == ImportEntry.Waiting || row.State == ImportEntry.Running),
            ct
        );
        if (active != null)
        {
            // It begins anew and passes over everything that is here already.
            active.SinceUtc = since < active.SinceUtc ? since : active.SinceUtc;
            (active.UntilUtc, active.Phase, active.Cursor) = (null, ImportEntry.Messages, null);
            active.UpdatedUtc = now;
            return;
        }
        db.Imports.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                UserId = db.UserScope,
                MailboxId = mailbox.Id,
                State = ImportEntry.Waiting,
                Phase = ImportEntry.Messages,
                SinceUtc = since,
                NextUtc = now,
                Version = 1,
                CreatedUtc = now,
                UpdatedUtc = now,
            }
        );
    }

    private async Task Save(MessagesDbContext db, Guid id, Action<MailboxEntry> change, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var row = await db.Mailboxes.SingleAsync(row => row.Id == id, ct);
        change(row);
        row.UpdatedUtc = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }
}
