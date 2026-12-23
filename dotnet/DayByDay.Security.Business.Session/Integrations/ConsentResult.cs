namespace DayByDay.Security.Business.Session.Integrations;

// Where to send the browser next, and who signed in when it was a sign-in.
public sealed record ConsentResult(string Destination, Guid? UserId);
