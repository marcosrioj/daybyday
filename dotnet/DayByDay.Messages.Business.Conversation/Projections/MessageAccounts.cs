using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Projections;

// Names the account that each conversation runs on, from what is saved here. It never asks a provider.
internal static class MessageAccounts
{
    public static MessageAccountDto Email(Guid id, string provider, string address) =>
        new(id, MessageChannels.Email, provider, address, address);

    // The user sees which phone it is by its last digits, and the number that other people see as a whole.
    public static MessageAccountDto Sms(UserKey key, PhoneEntry phone, LineEntry? line) =>
        new(
            phone.Id,
            MessageChannels.Sms,
            phone.Provider,
            PhoneRules.Mask(key.OpenPhone(phone.Id, phone.Number)),
            line?.Phone ?? ""
        );

    // The conversations of one account. A phone has those of its own provider, because a number of the simulation and a real
    // one never share any.
    public static IQueryable<ConversationEntry> Threads(MessagesDbContext db, Guid account) =>
        db
            .Conversations.AsNoTracking()
            .Where(row =>
                row.MailboxId == account
                || db.Assignments.Where(assignment => assignment.Id == row.AssignmentId)
                    .Any(assignment =>
                        db.Lines.Where(line => line.Id == assignment.LineId)
                            .Any(line =>
                                db.Phones.Any(phone => phone.Id == account && phone.Provider == line.Provider)
                            )
                    )
            );

    // By conversation. One whose phone is gone is missing.
    public static async Task<Dictionary<Guid, MessageAccountDto>> Of(
        MessagesDbContext db,
        UserKey key,
        IReadOnlyCollection<ConversationEntry> rows,
        CancellationToken ct
    )
    {
        var mailboxes = await Mailboxes(db, [.. rows.Select(row => row.MailboxId).OfType<Guid>()], ct);
        var assigned = rows.Select(row => row.AssignmentId).OfType<Guid>().Distinct().ToArray();
        var lines =
            assigned.Length == 0
                ? []
                : await db
                    .Assignments.AsNoTracking()
                    .Where(row => assigned.Contains(row.Id))
                    .Join(db.Lines, row => row.LineId, line => line.Id, (row, line) => new { row.Id, line })
                    .ToDictionaryAsync(row => row.Id, row => row.line, ct);
        var phones =
            lines.Count == 0
                ? []
                : await db.Phones.AsNoTracking().Where(row => row.RevokedUtc == null).ToArrayAsync(ct);
        var accounts = new Dictionary<Guid, MessageAccountDto>();
        foreach (var row in rows)
        {
            if (row.MailboxId is { } id && mailboxes.TryGetValue(id, out var mailbox))
            {
                accounts[row.Id] = Email(mailbox.Id, mailbox.Provider, mailbox.Address);
            }
            else if (
                row.AssignmentId is { } assignment
                && lines.TryGetValue(assignment, out var line)
                && phones.FirstOrDefault(phone => phone.Provider == line.Provider) is { } phone
            )
            {
                accounts[row.Id] = Sms(key, phone, line);
            }
        }
        return accounts;
    }

    public static async Task<Dictionary<Guid, MailboxEntry>> Mailboxes(
        MessagesDbContext db,
        Guid[] ids,
        CancellationToken ct
    ) =>
        ids.Length == 0
            ? []
            : await db
                .Mailboxes.AsNoTracking()
                .Where(row => ids.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, ct);
}
