using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.ListMailLabels;

// Gmail's own labels first, then the owner's labels by name.
internal sealed class ListMailLabelsQueryHandler(GoogleMail gmail, IGoogleMailCredentials credentials)
    : IRequestHandler<ListMailLabelsQuery, MailLabelDto[]>
{
    public async Task<MailLabelDto[]> Handle(ListMailLabelsQuery query, CancellationToken ct)
    {
        var access = await credentials.Require(ct);
        var labels = await gmail.Labels(access.Token, ct);
        return labels
            .Where(label => GoogleMail.ValidLabelId(label.Id) && !string.IsNullOrEmpty(label.Name))
            .Select(MailProjection.Label)
            .OrderBy(label => label.Type == "system" ? 0 : 1)
            .ThenBy(label => label.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(label => label.Id, StringComparer.Ordinal)
            .ToArray();
    }
}
