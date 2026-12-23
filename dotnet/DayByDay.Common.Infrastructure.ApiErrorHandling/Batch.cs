using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Common.Infrastructure.ApiErrorHandling;

// What every batch shares: how many items it takes, and that one failure never stops the others. The handler of a batch
// sends the command of a single record once per item.
public static class Batch
{
    public const int MaxItems = 100;

    // The response header with the operation of a write, so the caller can undo that write and nothing else. A batch is one
    // operation.
    public const string OperationHeader = "DayByDay-Operation";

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

    // Runs the items in order. A failure becomes the result of its own item. conflict names the code of a stale record.
    public static async Task<TResult[]> Each<TItem, TResult>(
        TItem?[]? items,
        Func<int, TItem?, Task<TResult>> run,
        Func<int, TItem?, ApiErrorBody, TResult> failed,
        string conflict = ApiErrorCatalog.EtagConflict
    )
        where TItem : class
    {
        var rows = Items(items);
        var results = new TResult[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            try
            {
                results[index] = await run(index, rows[index]);
            }
            catch (System.Exception error) when (error is not OperationCanceledException)
            {
                results[index] = failed(index, rows[index], ApiErrorCatalog.Describe(error, conflict));
            }
        }
        return results;
    }
}
