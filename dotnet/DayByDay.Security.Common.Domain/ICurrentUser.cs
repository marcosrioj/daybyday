namespace DayByDay.Security.Common.Domain;

// The user a request acts for. Code that reads or writes user data takes the ID from here, never from a request field.
// Reading it where nobody is signed in throws access_denied, so no work ever falls back to some default user.
public interface ICurrentUser
{
    Guid UserId { get; }

    // The name of the connected assistant that makes the request, or null when the user or background work does.
    string? Agent => null;

    // The channel that background work acts through, such as a text message, or null when the request itself says it.
    string? Source => null;

    // Whether the caller may do what needs this permission. The user and background work may do everything with the user's
    // own data. A connected assistant may do what the user granted it.
    bool Allows(string scope) => true;
}
