using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsStatus;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.GetMessageStatus;

// Everything that a client has to know before it shows or sends a message. It asks no provider.
internal sealed class GetMessageStatusQueryHandler(
    MessageStore store,
    MessageRights rights,
    Mailboxes mailboxes,
    EmailFiles files,
    SmsStore phones,
    SmsPolicy policy,
    ISender sender
) : IRequestHandler<GetMessageStatusQuery, MessageStatusDto>
{
    public async Task<MessageStatusDto> Handle(GetMessageStatusQuery query, CancellationToken ct)
    {
        var readable = rights.Channels(MessageRights.Read);
        await using var db = await store.Open(ct);
        var threads = db.Conversations.AsNoTracking().Where(row => readable.Contains(row.Channel));
        var loose = await db.Messages.CountAsync(
            row => row.ConversationId == null && row.NeedsReview && readable.Contains(row.Channel),
            ct
        );
        var accounts = new List<MessageAccountStatusDto>();
        if (rights.Any(MessageChannels.Email))
        {
            accounts.AddRange(await Email(db, ct));
        }
        var sms = rights.Any(MessageChannels.Sms) ? await sender.Send(new GetSmsStatusQuery(), ct) : null;
        if (sms != null && await Sms(db, sms, ct) is { } phone)
        {
            accounts.Add(phone);
        }
        var limits = files.Current;
        return new(
            [.. accounts],
            readable,
            await threads.SumAsync(row => row.Unread, ct),
            await threads.CountAsync(row => row.NeedsReview, ct) + loose,
            await ConversationLinks
                .Linked(db, threads)
                .CountAsync(row => row.NeedsReview || row.Unread > 0, ct),
            await db.Messages.CountAsync(
                row => row.State == MessageStates.Draft && readable.Contains(row.Channel),
                ct
            ),
            (int)policy.Keep.TotalDays,
            await MessageRetention.Days(db, ct),
            MessageNotices.Keeping,
            new(
                EmailRules.MaxRecipients,
                EmailRules.MaxSubject,
                EmailRules.MaxBody,
                limits.Files,
                limits.Bytes
            ),
            rights.May(MessageChannels.Sms, MessageRights.Read) ? sms : null,
            loose > 0 || await threads.AnyAsync(ct)
        );
    }

    // Every mailbox that is connected, and those that are not any more and still have something here: saved mail, the
    // agreement to save it, or a copy of earlier mail that waits for the account.
    private async Task<List<MessageAccountStatusDto>> Email(MessagesDbContext db, CancellationToken ct)
    {
        var reads = rights.May(MessageChannels.Email, MessageRights.Read);
        var rows = await db.Mailboxes.AsNoTracking().ToDictionaryAsync(row => row.Id, ct);
        var saved = reads
            ? await db
                .Emails.GroupBy(row => row.MailboxId)
                .Select(group => new { group.Key, Count = group.Count() })
                .ToDictionaryAsync(row => row.Key, row => row.Count, ct)
            : [];
        var imports = (
            await db
                .Imports.AsNoTracking()
                .Where(row => !db.Imports.Any(next => next.MailboxId == row.MailboxId && next.Id > row.Id))
                .ToArrayAsync(ct)
        ).ToDictionary(row => row.MailboxId);
        var connected = mailboxes.All();
        var found = connected
            .Select(mailbox =>
                Of(
                    MessageAccounts.Email(mailbox.Id, mailbox.Provider.Id, mailbox.Account.Email),
                    mailbox,
                    rows.GetValueOrDefault(mailbox.Id)
                )
            )
            .ToList();
        found.AddRange(
            rows.Values.Where(row =>
                    reads
                    && (
                        saved.ContainsKey(row.Id)
                        || row.KeptUtc != null
                        || imports.TryGetValue(row.Id, out var import) && import.FinishedUtc == null
                    )
                    && connected.All(mailbox => mailbox.Id != row.Id)
                )
                .OrderBy(row => row.Address, StringComparer.Ordinal)
                .Select(row => Of(MessageAccounts.Email(row.Id, row.Provider, row.Address), null, row))
        );
        return found;

        MessageAccountStatusDto Of(MessageAccountDto account, ConnectedMailbox? mailbox, MailboxEntry? row)
        {
            var (can, blocked) = CapabilityRules.Of(Needs(mailbox), mailbox != null);
            return new(
                account,
                mailbox != null,
                mailbox == null ? CapabilityRules.Disconnected
                    : row?.DisconnectedUtc != null ? "provider_reconnect"
                    : null,
                can,
                blocked,
                row?.KeptUtc,
                row is { KeptUtc: not null, KeptNotice: not MessageNotices.Keeping },
                row?.WatchedUntilUtc,
                row?.CheckedUtc,
                row?.Checked ?? 0,
                row?.Skipped ?? 0,
                row?.Ignored ?? 0,
                row?.Created ?? 0,
                row?.Failed ?? 0,
                row?.Error,
                saved.GetValueOrDefault(account.Id),
                imports.TryGetValue(account.Id, out var import) ? MailboxImports.Of(import) : null
            );
        }
    }

    private IEnumerable<CapabilityRules.Need> Needs(ConnectedMailbox? mailbox)
    {
        var channel = MessageChannels.Email;
        var (read, write, send) = (
            rights.May(channel, MessageRights.Read),
            rights.May(channel, MessageRights.Write),
            rights.May(channel, MessageRights.Send)
        );
        var manage = mailbox?.Account.CanManage == true;
        // Without a mailbox nothing is known of its service, and being disconnected is the reason.
        bool Can<T>()
            where T : class, IEmailProvider => mailbox == null || mailbox.Can<T>();
        return
        [
            new(CapabilityRules.Send, Can<IEmailSender>(), send),
            new(CapabilityRules.Reply, Can<IEmailSender>(), send),
            new(CapabilityRules.Forward, Can<IEmailSender>() && Can<IEmailReader>(), send),
            new(CapabilityRules.Drafts, true, write),
            new(CapabilityRules.Attachments, Can<IEmailReader>(), read),
            new(CapabilityRules.Search, Can<IEmailReader>(), read),
            new(CapabilityRules.Labels, Can<IEmailLabels>(), write, manage),
            new(CapabilityRules.Organize, Can<IEmailOrganizer>(), write, manage),
            new(CapabilityRules.Trash, Can<IEmailOrganizer>(), send, manage),
            new(CapabilityRules.Capture, Can<IEmailFeed>(), store.ForUser),
            new(CapabilityRules.Import, Can<IEmailReader>(), store.ForUser),
            new(CapabilityRules.Reminders, Can<IEmailSender>(), store.ForUser),
        ];
    }

    private async Task<MessageAccountStatusDto?> Sms(
        MessagesDbContext db,
        SmsStatusDto status,
        CancellationToken ct
    )
    {
        if (
            await store.FindKey(ct) is not { } key
            || await phones.Phone(db, ct) is not { } phone
            || status.Phone == null
        )
        {
            return null;
        }
        var route = await phones.Current(db, ct);
        var account = MessageAccounts.Sms(key, phone, route?.Line);
        var channel = MessageChannels.Sms;
        var ready = status.Problem == null;
        var send = rights.May(channel, MessageRights.Send);
        var (can, blocked) = CapabilityRules.Of(
            [
                new(CapabilityRules.Send, true, send, Ready: ready && status.Features.Participants),
                new(CapabilityRules.Reply, true, send, Ready: ready && status.Features.Replies),
                new(CapabilityRules.Forward, false, send),
                new(CapabilityRules.Drafts, true, rights.May(channel, MessageRights.Write), Ready: ready),
                new(CapabilityRules.Attachments, false, false),
                new(CapabilityRules.Search, false, false),
                new(CapabilityRules.Labels, false, false),
                new(CapabilityRules.Organize, false, false),
                new(CapabilityRules.Trash, false, false),
                new(CapabilityRules.Capture, true, store.ForUser),
                new(CapabilityRules.Import, false, false),
                new(
                    CapabilityRules.Reminders,
                    true,
                    store.ForUser,
                    Ready: ready && status.Features.Reminders
                ),
            ],
            connected: true
        );
        return new(
            account,
            true,
            status.Problem,
            can,
            blocked,
            phone.VerifiedUtc,
            false,
            null,
            null,
            0,
            0,
            0,
            0,
            0,
            null,
            rights.May(channel, MessageRights.Read)
                ? await db.Messages.CountAsync(row => row.Channel == channel, ct)
                : 0,
            null
        );
    }
}
