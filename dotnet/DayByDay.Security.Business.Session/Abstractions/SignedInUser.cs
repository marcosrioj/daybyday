namespace DayByDay.Security.Business.Session.Abstractions;

// Carries the user a sign-in just resolved from the command to the controller that starts the session.
public sealed class SignedInUser
{
    public Guid? UserId { get; set; }
}
