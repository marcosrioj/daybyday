using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Commands.AnswerBySms;
using DayByDay.Sms.Business.Message.Commands.AskBySms;
using DayByDay.Sms.Business.Message.Commands.CompleteBySms;
using DayByDay.Sms.Business.Message.Commands.ConfirmBySms;
using DayByDay.Sms.Business.Message.Commands.ControlSms;
using DayByDay.Sms.Business.Message.Commands.SnoozeBySms;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Receive;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.ApplySmsReceipt;

// A message is at most one command, and each command has a handler of its own. An opt-out comes before every command. The
// text is data from a stranger: it is matched against a few fixed words and never reaches an assistant or a model.
internal sealed class ApplySmsReceiptCommandHandler(SmsStore store, SmsReceipts receipts, ISender sender)
    : IRequestHandler<ApplySmsReceiptCommand, bool>
{
    public async Task<bool> Handle(ApplySmsReceiptCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await receipts.Open(db, command.ReceiptId, ct) is not { } letter)
        {
            return false;
        }
        IRequest<bool>? next =
            letter.Receipt.Control != null
                ? new ControlSmsCommand(command.ReceiptId)
                : letter.Command?.Word switch
                {
                    ReplyRules.Done => new CompleteBySmsCommand(command.ReceiptId),
                    ReplyRules.Snooze => new SnoozeBySmsCommand(command.ReceiptId),
                    ReplyRules.Confirm => new ConfirmBySmsCommand(command.ReceiptId),
                    ReplyRules.Ask => new AskBySmsCommand(command.ReceiptId),
                    ReplyRules.Reply => new AnswerBySmsCommand(command.ReceiptId),
                    _ => null,
                };
        if (next == null)
        {
            await receipts.Review(db, letter, letter.Payload.Files > 0 ? "file" : "no_code", ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        // The handler takes the lock again and reads the message in its own transaction.
        await transaction.RollbackAsync(ct);
        return await sender.Send(next, ct);
    }
}
