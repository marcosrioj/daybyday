namespace DayByDay.Security.Business.Session.Users.Abstractions;

// Ends every browser session of a user, for example when the owner removes or disables them.
public interface IUserSessions
{
    void RevokeUser(Guid userId);
}
