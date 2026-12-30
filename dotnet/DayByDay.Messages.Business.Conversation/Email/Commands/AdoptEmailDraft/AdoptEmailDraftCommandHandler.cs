using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.AdoptEmailDraft;

// The mailbox keeps the draft. Here it gets a conversation, an ID and a version like every other one.
internal sealed class AdoptEmailDraftCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailDrafts drafts
) : IRequestHandler<AdoptEmailDraftCommand, Guid>
{
    public async Task<Guid> Handle(AdoptEmailDraftCommand command, CancellationToken ct)
    {
        var name = MailboxRules.DraftId(command.RemoteId);
        var session = await mailboxes.RequireManage<IEmailDrafts>(command.AccountId, ct);
        var item = (await session.Use<IEmailDrafts>().GetDraft(session.Token, name, full: true, ct)).Message!;
        var content = EmailReading.Read(session.Use<IEmailReader>(), item);
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (
            await db
                .Emails.Where(row => row.MailboxId == session.Id && row.DraftId == name)
                .Select(row => (Guid?)row.Id)
                .SingleOrDefaultAsync(ct) is
            { } known
        )
        {
            return known;
        }
        var mailbox = await mailboxes.Row(db, mailboxes.Choose(session.Id), ct);
        var id = await drafts.Adopt(db, key, mailbox, name, item, content, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return id;
    }
}
