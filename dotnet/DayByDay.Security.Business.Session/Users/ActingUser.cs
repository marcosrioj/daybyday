namespace DayByDay.Security.Business.Session.Users;

// Background work that serves one user at a time, such as the sync worker, names that user here. A request
// never sets it. Without it a scope acts for the signed-in user, or for the owner outside a request.
public sealed class ActingUser
{
    public Guid? Id { get; set; }
}
