namespace DayByDay.Security.Business.Session.Users;

// Background work that serves one user at a time, such as a sync run, names that user here. No request sets it.
public sealed class ActingUser
{
    public Guid? Id { get; set; }
}
