using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Api.Host.Configuration;

// Never falls back to the ordinary Calendar and Tasks client for an agent request.
public sealed class GoogleOccurrenceCredentials(GoogleAccessTokens tokens) : IGoogleOccurrenceCredentials
{
    public ValueTask<string?> GetAccessToken(CancellationToken ct) => tokens.GetScheduleToken(ct);
}
