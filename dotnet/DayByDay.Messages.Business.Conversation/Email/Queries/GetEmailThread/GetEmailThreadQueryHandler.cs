using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailThread;

// Gmail returns a conversation oldest first. Keep the newest messages and list the IDs of earlier ones.
internal sealed class GetEmailThreadQueryHandler(MessageStore store, Mailboxes mailboxes)
    : IRequestHandler<GetEmailThreadQuery, EmailThreadDto>
{
    public async Task<EmailThreadDto> Handle(GetEmailThreadQuery query, CancellationToken ct)
    {
        var id = MailboxRules.ThreadId(query.RemoteThreadId);
        var session = await mailboxes.Require(query.AccountId, ct);
        var thread = await session.Use<IEmailReader>().GetThread(session.Token, id, full: true, ct);
        var messages = thread.Messages ?? [];
        var earlier = Math.Max(0, messages.Length - EmailLimits.MaxThreadMessages);
        var names = messages.Select(message => message.Id).ToArray();
        await using var db = await store.Open(ct);
        var saved = await db
            .Emails.Where(row => row.MailboxId == session.Id && names.Contains(row.ExternalId!))
            .ToDictionaryAsync(row => row.ExternalId!, row => (Guid?)row.Id, ct);
        return new(
            thread.Id,
            messages.Length,
            [
                .. messages
                    .Skip(earlier)
                    .Select(message =>
                        EmailProjection.Message(
                            session.Provider,
                            message,
                            EmailLimits.MaxThreadMessageText,
                            saved.GetValueOrDefault(message.Id)
                        )
                    ),
            ],
            [.. names.Take(earlier)]
        );
    }
}
