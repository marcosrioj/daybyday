namespace DayByDay.Models.Planning.Dtos.GoogleConnection;

public sealed class GoogleConnectRequestDto
{
    public required string Code { get; init; }
    public required string State { get; init; }
}
