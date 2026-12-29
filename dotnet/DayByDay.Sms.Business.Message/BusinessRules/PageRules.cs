using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Common.Persistence.Entities;

namespace DayByDay.Sms.Business.Message.BusinessRules;

internal static class PageRules
{
    public static void Check(int offset, int limit)
    {
        if (offset < 0)
        {
            throw Rejected("offset", "Use 0 or more.");
        }
        if (limit is < 1 or > SmsLimits.MaxPage)
        {
            throw Rejected("limit", $"Use 1 to {SmsLimits.MaxPage}.");
        }
    }

    public static void Check(SmsThreadQueryDto query)
    {
        Check(query.Offset, query.Limit);
        if (query.Search?.Length > SmsLimits.MaxSearch)
        {
            throw Rejected("search", $"Use at most {SmsLimits.MaxSearch} characters.");
        }
        if (query.ItemKind is not (null or ConversationEntry.Task or ConversationEntry.Event))
        {
            throw Rejected("itemKind", "Use task or event.");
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
        ApiErrorException.Rejected("invalid_sms", field, reason);
}
