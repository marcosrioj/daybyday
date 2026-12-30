using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

internal static class PageRules
{
    public static void Offset(int offset)
    {
        if (offset < 0)
        {
            throw Rejected("offset", "Use 0 or more.");
        }
    }

    public static void Check(int offset, int limit)
    {
        Offset(offset);
        if (limit is < 1 or > MessageLimits.MaxPage)
        {
            throw Rejected("limit", $"Use 1 to {MessageLimits.MaxPage}.");
        }
    }

    public static void Check(MessageThreadQueryDto query)
    {
        Check(query.Offset, query.Limit);
        if (query.Search?.Length > MessageLimits.MaxSearch)
        {
            throw Rejected("search", $"Use at most {MessageLimits.MaxSearch} characters.");
        }
        if (query.ItemKind is not (null or ConversationEntry.Task or ConversationEntry.Event))
        {
            throw Rejected("itemKind", "Use task or event.");
        }
        if (query.State is not (null or ConversationEntry.Open or ConversationEntry.Closed))
        {
            throw Rejected("state", "Use open or closed.");
        }
        if (query.Kind is not (null or ConversationEntry.Guest or ConversationEntry.Personal))
        {
            throw Rejected("kind", "Use guest or personal.");
        }
        if ((query.ItemKind == null) != (query.ItemId == null))
        {
            throw Rejected("itemId", "Use itemKind and itemId together.");
        }
    }

    private static ApiErrorException Rejected(string field, string reason) =>
        ApiErrorException.Rejected("invalid_message", field, reason);
}
