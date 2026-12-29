using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.CompleteBySms;

// Only the owner, only a task that is still what the reminder said, and only when completing it means one thing. A repeating
// task, one with open steps or one that belongs to another calendar is left for the owner to complete in DayByDay.
internal sealed class CompleteBySmsCommandHandler(
    SmsStore store,
    SmsReceipts receipts,
    SmsNotices notices,
    SmsPolicy policy,
    ITasksService tasks
) : IRequestHandler<CompleteBySmsCommand, bool>
{
    public async Task<bool> Handle(CompleteBySmsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await receipts.Open(db, command.ReceiptId, ct) is not { } letter)
        {
            return false;
        }
        var (match, problem) = await receipts.Find(db, letter, command.Target, ct);
        problem ??=
            !policy.ActionsOn ? "not_enabled"
            : !match!.Same ? "item_changed"
            : match.Item is not { Simple: true } ? "needs_sign_in"
            : null;
        if (problem != null)
        {
            await receipts.Review(db, letter, problem, match?.Thread, ct);
        }
        else
        {
            var item = match!.Item!;
            // It can be complete already, after an interruption or in DayByDay. Then there is nothing left to do.
            if (!item.Completed)
            {
                await tasks.SetCompletion(item.Id, new(item.Version, item.ListId!, item.Date, true), ct);
            }
            receipts.Keep(
                db,
                letter,
                MessageEntry.Done,
                MessageEntry.Owner,
                match.Thread,
                null,
                read: command.Target.Read
            );
            if (command.Target.Chosen)
            {
                var zone = LocalTime.Find(match.Phone.Zone) ?? TimeZoneInfo.Utc;
                await notices.Answer(
                    db,
                    letter.Key,
                    letter.Receipt.Id,
                    match.Route,
                    match.Phone,
                    match.Thread,
                    (_, titles) => WordingRules.Completed(item, zone, titles),
                    ct
                );
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
