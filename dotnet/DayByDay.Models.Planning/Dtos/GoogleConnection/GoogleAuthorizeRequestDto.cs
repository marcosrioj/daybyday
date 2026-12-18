namespace DayByDay.Models.Planning.Dtos.GoogleConnection;

public sealed class GoogleAuthorizeRequestDto
{
    public required string ClientId { get; init; }
    public required string ClientSecret { get; init; }
}
