namespace DayByDay.Models.Security.Dtos.OAuth;

// The user's answer to a pending authorization. Scopes are the permissions to grant when approving, and CentralMemory says
// whether DayByDay is the user's central memory for this assistant. An approval without it is refused.
public sealed record OAuthDecisionDto(bool Approve, string[] Scopes, bool? CentralMemory = null);
