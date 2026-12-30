using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Queries.SearchEmail;
using DayByDay.Messages.Business.Conversation.Queries.ListThreads;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.SearchMessages;

// A search reads what DayByDay saved or asks the mailbox, and never both at once, because their pages have nothing in common.
internal sealed class SearchMessagesQueryHandler(MessageRights rights, ISender sender)
    : IRequestHandler<SearchMessagesQuery, MessageSearchResultDto>
{
    private const string History = "history";
    private const string Mailbox = "mailbox";

    public async Task<MessageSearchResultDto> Handle(SearchMessagesQuery query, CancellationToken ct)
    {
        var request = query.Request;
        switch (request.Source)
        {
            case History when request is { LabelIds: null, IncludeSpamTrash: false, PageToken: null }:
                return new(
                    await sender.Send(
                        new ListThreadsQuery(
                            new(
                                request.Query,
                                Offset: request.Offset,
                                Limit: request.Limit,
                                Channel: request.Channel,
                                AccountId: request.AccountId
                            )
                        ),
                        ct
                    ),
                    null
                );
            case Mailbox when request is { Channel: null or MessageChannels.Email, Offset: 0 }:
                rights.Require(MessageChannels.Email, MessageRights.Read);
                return new(
                    null,
                    await sender.Send(
                        new SearchEmailQuery(
                            new(
                                request.AccountId,
                                request.Query,
                                request.LabelIds,
                                request.IncludeSpamTrash,
                                request.PageToken,
                                request.Limit
                            )
                        ),
                        ct
                    )
                );
            case History:
            case Mailbox:
                throw ApiErrorException.Rejected(
                    "invalid_message",
                    "source",
                    "labelIds, includeSpamTrash and pageToken belong to the mailbox, and channel and offset to the history."
                );
            default:
                throw ApiErrorException.Rejected("invalid_message", "source", "Use history or mailbox.");
        }
    }
}
