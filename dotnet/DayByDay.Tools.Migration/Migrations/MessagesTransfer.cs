using System.Text.Json;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Messages.Common.Persistence.Keys;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Tools.Migration.Migrations;

// Moves what other places held about messages into the tables of the module: what OpenAI may do with the texts to a phone,
// and the two documents about mail of each user. It needs no key, because none of it was encrypted, and calls no provider.
// A choice keeps the effect it had. Uses that are new stay off until the user turns them on.
internal sealed class MessagesTransfer(
    SecurityDbContext security,
    MessagesDbContext messages,
    DateTimeOffset now
)
{
    public const string Mail = "mail";
    public const string Bell = "notifications";
    private const string Gmail = "google";
    private const string DefaultZone = "America/Vancouver";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    // The documents as the version before wrote them.
    private sealed record MailState(
        bool TriageEnabled,
        string? TaskListId,
        string? Zone,
        string? WatchProvider,
        string? WatchEmail,
        string? Position,
        string? Resume,
        DateTimeOffset? WatchExpiresUtc,
        string[]? Handled,
        DateTimeOffset? LastSyncUtc,
        int LastChecked,
        int LastSkipped,
        int LastIgnored,
        int LastCreated,
        int LastFailed,
        string? LastError,
        MailFailure[]? Failures
    );

    private sealed record MailFailure(string MessageId, DateTimeOffset FailedUtc, string Code);

    private sealed record MailNotice(
        Guid Id,
        string Kind,
        string RecordId,
        string? ListId,
        DateTimeOffset CreatedUtc,
        bool Read
    );

    private int mailboxes;
    private int receipts;
    private int preferences;
    private int notifications;

    public async Task Run(IReadOnlyList<FormerSmsDbContext.Choice> phones, CancellationToken ct)
    {
        await messages.Conversations.IgnoreQueryFilters()
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastUtc, row => row.UpdatedUtc), ct);
        foreach (var phone in phones)
        {
            Add(Choices(phone));
        }
        var documents = await security
            .UserDocuments.Where(row => row.Name == Mail || row.Name == Bell)
            .OrderBy(row => row.UserId)
            .ToListAsync(ct);
        foreach (var document in documents)
        {
            if (document.Name == Mail)
            {
                await MoveMail(document.UserId, Read<MailState>(document), ct);
            }
            else
            {
                MoveBell(document.UserId, Read<MailNotice[]>(document));
            }
        }
        await messages.SaveChangesAsync(ct);
        messages.ChangeTracker.Clear();
        await Check(ct);
        security.UserDocuments.RemoveRange(documents);
        await security.SaveChangesAsync(ct);
        Console.WriteLine(
            $"Moved to messages: {mailboxes} mailboxes, {receipts} messages already handled, {preferences} choices, {notifications} notifications."
        );
    }

    // Reading let OpenAI understand replies and act on them. Sorting counted only together with it.
    private PreferenceEntry Choices(FormerSmsDbContext.Choice phone)
    {
        var sorting = phone.Reading && phone.Sorting;
        return new PreferenceEntry
        {
            Id = Guid.CreateVersion7(),
            UserId = phone.UserId,
            Channel = MessageChannels.Sms,
            AccountId = phone.Id,
            Replies = phone.Reading,
            Matching = phone.Reading,
            Confirmations = phone.Reading,
            Actions = phone.Reading,
            Relay = phone.Reading,
            Sorting = sorting,
            Creation = sorting ? PreferenceEntry.Automatic : PreferenceEntry.Off,
            Linking = sorting,
            Suggestions = sorting,
            // The result went out as a text, and the bell said nothing.
            Notices = false,
            AllowedUtc = phone.Reading ? now : null,
            AllowedNotice = phone.Reading ? MessageNotices.Former : null,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
    }

    private async Task MoveMail(Guid user, MailState state, CancellationToken ct)
    {
        var provider = state.WatchProvider ?? Gmail;
        var connected = await security
            .Integrations.Where(row => row.UserId == user && row.Provider == provider)
            .Select(row => row.Email)
            .SingleOrDefaultAsync(ct);
        // A stopped watch cleared the address, even when it left failures behind. A connection today can belong
        // to a different mailbox. It proves neither the origin of those messages nor permission to read new ones.
        var address = state.WatchEmail;
        MailboxEntry? mailbox = null;
        if (address != null)
        {
            mailbox = new MailboxEntry
            {
                Id = MailboxIds.Of(user, provider, address),
                UserId = user,
                Provider = provider,
                Address = address.Trim().ToLowerInvariant(),
                WatchedUntilUtc = state.WatchExpiresUtc,
                // A part that did not finish goes on where it stopped. What was handled in it is known by its ID.
                Position = state.Resume ?? state.Position,
                CheckUtc = state.TriageEnabled && state.Position != null ? now : null,
                CheckedUtc = state.LastSyncUtc,
                Checked = state.LastChecked,
                Skipped = state.LastSkipped,
                Ignored = state.LastIgnored,
                Created = state.LastCreated,
                Failed = state.LastFailed,
                Error = Code(state.LastError),
                DisconnectedUtc = string.Equals(address, connected, StringComparison.OrdinalIgnoreCase)
                    ? null
                    : now,
                Version = 1,
                CreatedUtc = now,
                UpdatedUtc = now,
            };
            messages.Mailboxes.Add(mailbox);
            mailboxes++;
        }
        else if (state.Position != null || state.Resume != null || state.WatchExpiresUtc != null)
        {
            throw new InvalidOperationException("A mail document has a watch without a mailbox. Nothing was changed.");
        }
        MoveHandled(user, provider, mailbox?.Id, state);
        Add(
            new PreferenceEntry
            {
                Id = Guid.CreateVersion7(),
                UserId = user,
                Channel = MessageChannels.Email,
                AccountId = mailbox?.Id,
                Replies = false,
                Matching = false,
                Confirmations = false,
                Actions = false,
                Relay = false,
                Sorting = state.TriageEnabled,
                Creation = state.TriageEnabled ? PreferenceEntry.Automatic : PreferenceEntry.Off,
                Linking = false,
                Suggestions = false,
                Notices = true,
                TaskListId = state.TaskListId,
                Zone = state.Zone ?? DefaultZone,
                AllowedUtc = state.TriageEnabled && mailbox != null ? now : null,
                AllowedNotice = state.TriageEnabled && mailbox != null ? MessageNotices.Former : null,
                Version = 1,
                CreatedUtc = now,
                UpdatedUtc = now,
            }
        );
    }

    // A message that was handled is never sorted again, so its ID stays. Nothing says what was in it.
    private void MoveHandled(Guid user, string provider, Guid? mailbox, MailState state)
    {
        var failures = (state.Failures ?? [])
            .GroupBy(item => item.MessageId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        foreach (var id in (state.Handled ?? []).Union(failures.Keys, StringComparer.Ordinal))
        {
            var failure = failures.GetValueOrDefault(id);
            var time = failure?.FailedUtc ?? now;
            messages.Receipts.Add(
                new ReceiptEntry
                {
                    Id = Guid.CreateVersion7(),
                    UserId = user,
                    Channel = MessageChannels.Email,
                    MailboxId = mailbox,
                    Provider = provider,
                    Account = mailbox?.ToString("N") ?? $"unbound:{user:N}",
                    ExternalId = id,
                    Sender = "",
                    State = ReceiptEntry.Done,
                    Outcome = failure == null ? ReceiptEntry.Handled : ReceiptEntry.Failed,
                    Reason = Code(failure?.Code),
                    CreatedUtc = time,
                    FinishedUtc = time,
                }
            );
            receipts++;
        }
    }

    // Only the record reference is needed. The bell reads the current title from Planning.
    private void MoveBell(Guid user, MailNotice[] items)
    {
        foreach (var item in items)
        {
            messages.Notifications.Add(
                new NotificationEntry
                {
                    Id = item.Id,
                    UserId = user,
                    Kind = NotificationEntry.Record,
                    ItemKind = item.Kind,
                    ItemId = item.RecordId,
                    ListId = item.ListId,
                    CreatedUtc = item.CreatedUtc,
                    ReadUtc = item.Read ? item.CreatedUtc : null,
                }
            );
            notifications++;
        }
    }

    private void Add(PreferenceEntry row)
    {
        messages.Preferences.Add(row);
        preferences++;
    }

    // The errors of a mailbox have the name of their channel now.
    private static string? Code(string? code) =>
        code switch
        {
            "invalid_mail" => "invalid_message",
            not null when code.StartsWith("mail_", StringComparison.Ordinal) => "e" + code,
            _ => code,
        };

    private static T Read<T>(UserDocumentEntry document)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(document.Content, Json) ?? throw new JsonException();
        }
        catch (JsonException)
        {
            throw new InvalidOperationException(
                $"The document {document.Name} of user {document.UserId} cannot be read. Nothing was changed."
            );
        }
    }

    // What is in the tables has to be what was counted while it was read.
    private async Task Check(CancellationToken ct)
    {
        if (
            await messages.Mailboxes.IgnoreQueryFilters().CountAsync(ct) != mailboxes
            || await messages
                .Receipts.IgnoreQueryFilters()
                .CountAsync(row => row.Channel == MessageChannels.Email, ct) != receipts
            || await messages.Preferences.IgnoreQueryFilters().CountAsync(ct) != preferences
            || await messages.Notifications.IgnoreQueryFilters().CountAsync(ct) != notifications
        )
        {
            throw new InvalidOperationException("Not everything about messages was moved. Nothing was changed.");
        }
    }
}
