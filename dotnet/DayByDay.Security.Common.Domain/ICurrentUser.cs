namespace DayByDay.Security.Common.Domain;

// The user a request acts for. Code that reads or writes user data takes the ID from here, never from a request field.
public interface ICurrentUser
{
    Guid UserId { get; }
}
