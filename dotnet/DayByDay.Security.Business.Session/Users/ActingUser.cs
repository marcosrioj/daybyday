namespace DayByDay.Security.Business.Session.Users;

// Background work that serves one user at a time, such as a sync run, names that user here. A sign-in names the person who has
// just been identified. No other request sets it.
public sealed class ActingUser
{
    public Guid? Id { get; set; }
}
