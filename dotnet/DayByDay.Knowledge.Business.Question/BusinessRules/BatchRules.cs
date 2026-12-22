using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Knowledge.Business.Question.BusinessRules;

internal static class BatchRules
{
    public const int MaxItems = 100;

    public static T[] Items<T>(T[]? items) =>
        items is { Length: >= 1 and <= MaxItems }
            ? items
            : throw new ApiErrorException("invalid_batch")
            {
                Details = new Dictionary<string, object?>
                {
                    ["field"] = "items",
                    ["reason"] = $"Send 1 to {MaxItems} items.",
                    ["min"] = 1,
                    ["max"] = MaxItems,
                },
            };
}
