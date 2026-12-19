using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailDraft;

internal sealed class GetMailDraftQueryHandler(GoogleMail gmail, IGoogleMailCredentials credentials)
    : IRequestHandler<GetMailDraftQuery, MailDraftDto>
{
    public async Task<MailDraftDto> Handle(GetMailDraftQuery query, CancellationToken ct)
    {
        var id = MailboxRules.DraftId(query.Id);
        var access = await credentials.Require(ct);
        var draft = await gmail.GetDraft(access.Token, id, full: true, ct);
        return new MailDraftDto(draft.Id, MailProjection.Message(draft.Message!, MailLimits.MaxMessageText));
    }
}
