namespace DayByDay.Security.Business.Session.Users;

// Background work that serves one user at a time, such as a sync run, names that user here. No request sets it.
public sealed class ActingUser
{
    public Guid? Id { get; set; }

    // The channel the work acts through, such as sms for a reply by text message. Null for work of the installation itself.
    public string? Source { get; set; }
}
