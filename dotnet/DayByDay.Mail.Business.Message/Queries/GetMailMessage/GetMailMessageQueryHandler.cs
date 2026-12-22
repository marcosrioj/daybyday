using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailMessage;

internal sealed class GetMailMessageQueryHandler(Mailboxes mailboxes)
    : IRequestHandler<GetMailMessageQuery, MailMessageDto>
{
    public async Task<MailMessageDto> Handle(GetMailMessageQuery query, CancellationToken ct)
    {
        var id = MailboxRules.MessageId(query.Id);
        var access = await mailboxes.Require(ct);
        var message = await access.Provider.Get(access.Token, id, ct);
        return MailProjection.Message(access.Provider, message, MailLimits.MaxMessageText);
    }
}
