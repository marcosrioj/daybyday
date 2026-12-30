using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.ListEmailLabels;

// The provider's own labels first, then the user's labels by name.
internal sealed class ListEmailLabelsQueryHandler(MessageRights rights, Mailboxes mailboxes)
    : IRequestHandler<ListEmailLabelsQuery, EmailLabelDto[]>
{
    public async Task<EmailLabelDto[]> Handle(ListEmailLabelsQuery query, CancellationToken ct)
    {
        rights.Require(MessageChannels.Email, MessageRights.Read);
        var session = await mailboxes.Require(query.AccountId, ct);
        return
        [
            .. (await session.Use<IEmailLabels>().Labels(session.Token, ct))
                .Where(label => EmailIds.Valid(label.Id) && !string.IsNullOrEmpty(label.Name))
                .Select(EmailProjection.Label)
                .OrderBy(label => label.Type == "system" ? 0 : 1)
                .ThenBy(label => label.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(label => label.Id, StringComparer.Ordinal),
        ];
    }
}
