namespace DayByDay.Api.Mcp;

// The reply of a batch tool: counts for a quick check and one result per item in submission order.
internal sealed record BatchOutcome<T>(int Succeeded, int Failed, T[] Results);
