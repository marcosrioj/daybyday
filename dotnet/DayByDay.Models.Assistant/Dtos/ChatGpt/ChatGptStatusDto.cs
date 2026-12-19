namespace DayByDay.Models.Assistant.Dtos.ChatGpt;

// SignIn is idle, pending or failed. Failure names a stable reason without provider text.
public sealed record ChatGptStatusDto(
    bool Connected,
    bool PlanEnabled,
    string? Email,
    string? Model,
    string? Effort,
    string SignIn,
    string? SignInError,
    DateTimeOffset? RenewByUtc
);
