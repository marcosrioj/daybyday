using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailMessage;

internal sealed class GetMailMessageQueryHandler(GoogleMail gmail, IGoogleMailCredentials credentials)
    : IRequestHandler<GetMailMessageQuery, MailMessageDto>
{
    public async Task<MailMessageDto> Handle(GetMailMessageQuery query, CancellationToken ct)
    {
        var id = MailboxRules.MessageId(query.Id);
        var access = await credentials.Require(ct);
        var message = await gmail.Get(access.Token, id, ct);
        return MailProjection.Message(message, MailLimits.MaxMessageText);
    }
}
