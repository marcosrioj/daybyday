namespace DayByDay.Models.Security.Dtos.Session;

// TaskOccurrences asks for the optional read-only schedule consent, which uses the separate schedule client.
public sealed class GoogleConnectRequestDto
{
    public bool TaskOccurrences { get; init; }
}
