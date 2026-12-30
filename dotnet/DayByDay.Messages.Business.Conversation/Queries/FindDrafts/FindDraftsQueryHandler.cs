using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Queries.ListEmailDrafts;
using DayByDay.Messages.Business.Conversation.Queries.ListDrafts;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.FindDrafts;

internal sealed class FindDraftsQueryHandler(MessageRights rights, ISender sender)
    : IRequestHandler<FindDraftsQuery, MessageDraftFindDto>
{
    public async Task<MessageDraftFindDto> Handle(FindDraftsQuery query, CancellationToken ct)
    {
        var filter = query.Filter;
        if (!filter.Mailbox)
        {
            return filter is { Query: null, PageToken: null }
                ? new(await sender.Send(new ListDraftsQuery(filter), ct), null)
                : throw ApiErrorException.Rejected(
                    "invalid_message",
                    "mailbox",
                    "query and pageToken belong to the mailbox. Send mailbox true with them."
                );
        }
        rights.Require(MessageChannels.Email, MessageRights.Read);
        return new(
            null,
            await sender.Send(
                new ListEmailDraftsQuery(new(filter.AccountId, filter.Query, filter.PageToken, filter.Limit)),
                ct
            )
        );
    }
}
