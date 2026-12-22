namespace DayByDay.Models.Security.Dtos.Session;

// The browser session. Email, role and expiry are set once signed in. Providers lists the accounts a person can sign in
// with, and is empty until the host has a client for one.
public sealed record SessionDto(
    bool Authenticated,
    string Csrf,
    DateTimeOffset? ExpiresUtc,
    string? Email,
    string? Role,
    SignInProviderDto[] Providers
);
