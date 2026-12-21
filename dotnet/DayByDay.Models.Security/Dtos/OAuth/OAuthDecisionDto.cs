namespace DayByDay.Models.Security.Dtos.OAuth;

// The owner's answer to a pending authorization. Scopes are the permissions to grant when approving.
public sealed record OAuthDecisionDto(bool Approve, string[] Scopes);
