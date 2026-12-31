using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Messages.Common.Persistence.Keys;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Settings;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.RestoreMessageChoices;

// Puts back the choices of the named scopes, and leaves every other one alone. A backup never lets OpenAI read an account: an
// agreement of now stays only when it covers what the backup turns on, and otherwise the settings ask for it.
internal sealed class RestoreMessageChoicesCommandHandler(MessageStore store, TimeProvider clock)
    : IRequestHandler<RestoreMessageChoicesCommand, bool>
{
    public async Task<bool> Handle(RestoreMessageChoicesCommand command, CancellationToken ct)
    {
        Array.ForEach(command.Choices, Check);
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var rows = await db.Preferences.ToListAsync(ct);
        foreach (var choice in command.Choices)
        {
            var row = Row(db, rows, choice, now);
            if (row.AllowedNotice != MessageNotices.Reading && ChoiceRules.Widens(row, choice))
            {
                row.AllowedUtc = null;
                row.AllowedNotice = null;
            }
            ChoiceRules.Set(row, choice, now);
            row.UnlinkedKeepDays = choice.UnlinkedKeepDays;
        }
        await db.SaveChangesAsync(ct);
        await db.Mailboxes.ExecuteUpdateAsync(set => set.SetProperty(row => row.CheckUtc, now), ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private static PreferenceEntry Row(
        MessagesDbContext db,
        List<PreferenceEntry> rows,
        MessageChoiceDto choice,
        DateTimeOffset now
    )
    {
        Guid? account = choice is { Provider: { } provider, Address: { } address }
            ? MailboxIds.Of(db.UserScope, provider, address)
            : null;
        if (rows.Find(row => row.Channel == choice.Channel && row.AccountId == account) is { } found)
        {
            return found;
        }
        var row = new PreferenceEntry
        {
            Id = Guid.CreateVersion7(),
            UserId = db.UserScope,
            Channel = choice.Channel,
            AccountId = account,
            CreatedUtc = now,
        };
        rows.Add(row);
        db.Preferences.Add(row);
        return row;
    }

    private static void Check(MessageChoiceDto choice)
    {
        ChoiceRules.Check(choice);
        if (
            choice is not ({ Provider: null, Address: null } or { Provider: not null, Address: not null })
            || (choice.Provider != null && choice.Channel != MessageChannels.Email)
        )
        {
            throw ChoiceRules.Rejected("address", "Only a mailbox has a provider and an address.");
        }
    }
}
