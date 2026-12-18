using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Api.Host.Configuration;

// Never fall back to the ordinary Calendar and Tasks client for an agent request.
public sealed class GoogleOccurrenceCredentials(GoogleGrantStore grants, TimeProvider clock, HttpClient http)
    : IGoogleOccurrenceCredentials,
        IDisposable
{
    private readonly GoogleCalendarCredentials credentials = new(grants.ForOccurrences(), clock, http);

    public ValueTask<string?> GetAccessToken(CancellationToken ct) => credentials.GetAccessToken(ct);

    public void Dispose() => credentials.Dispose();
}
