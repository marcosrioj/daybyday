using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailThread;

// Gmail returns a conversation oldest first. Keep the newest messages and list the IDs of earlier ones.
internal sealed class GetMailThreadQueryHandler(Mailboxes mailboxes)
    : IRequestHandler<GetMailThreadQuery, MailThreadDto>
{
    public async Task<MailThreadDto> Handle(GetMailThreadQuery query, CancellationToken ct)
    {
        var id = MailboxRules.ThreadId(query.Id);
        var access = await mailboxes.Require(ct);
        var thread = await access.Provider.GetThread(access.Token, id, full: true, ct);
        var messages = thread.Messages ?? [];
        var earlier = messages.Length - MailLimits.MaxThreadMessages;
        return new MailThreadDto(
            thread.Id,
            messages.Length,
            messages
                .Skip(Math.Max(0, earlier))
                .Select(message =>
                    MailProjection.Message(access.Provider, message, MailLimits.MaxThreadMessageText)
                )
                .ToArray(),
            messages.Take(Math.Max(0, earlier)).Select(message => message.Id).ToArray()
        );
    }
}
