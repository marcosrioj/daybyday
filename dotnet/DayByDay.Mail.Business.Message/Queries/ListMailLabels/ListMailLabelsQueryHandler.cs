using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.ListMailLabels;

// The provider's own labels first, then the user's labels by name.
internal sealed class ListMailLabelsQueryHandler(Mailboxes mailboxes)
    : IRequestHandler<ListMailLabelsQuery, MailLabelDto[]>
{
    public async Task<MailLabelDto[]> Handle(ListMailLabelsQuery query, CancellationToken ct)
    {
        var access = await mailboxes.Require(ct);
        var labels = await access.Provider.Labels(access.Token, ct);
        return labels
            .Where(label => MailIds.Valid(label.Id) && !string.IsNullOrEmpty(label.Name))
            .Select(MailProjection.Label)
            .OrderBy(label => label.Type == "system" ? 0 : 1)
            .ThenBy(label => label.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(label => label.Id, StringComparer.Ordinal)
            .ToArray();
    }
}
