using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Dtos.Settings;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.ListMessageChoices;

// Every choice that can move to another installation, for a backup. Those for one phone stay here, because its number is not
// part of a backup.
internal sealed class ListMessageChoicesQueryHandler(MessageStore store)
    : IRequestHandler<ListMessageChoicesQuery, MessageChoiceDto[]>
{
    public async Task<MessageChoiceDto[]> Handle(ListMessageChoicesQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var mailboxes = await db.Mailboxes.AsNoTracking().ToDictionaryAsync(row => row.Id, ct);
        var rows = await db.Preferences.AsNoTracking().ToArrayAsync(ct);
        return
        [
            .. rows.Where(row => row.AccountId == null || mailboxes.ContainsKey(row.AccountId.Value))
                .Select(row =>
                    row.AccountId is { } account
                        ? ChoiceRules.Of(row, mailboxes[account].Provider, mailboxes[account].Address)
                        : ChoiceRules.Of(row, null, null)
                )
                .Where(choice =>
                    choice != ChoiceRules.Nothing(choice.Channel, choice.Provider, choice.Address)
                )
                .OrderBy(choice => choice.Channel, StringComparer.Ordinal)
                .ThenBy(choice => choice.Provider, StringComparer.Ordinal)
                .ThenBy(choice => choice.Address, StringComparer.Ordinal),
        ];
    }
}
