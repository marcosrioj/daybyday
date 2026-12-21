namespace DayByDay.Security.Business.Session.Abstractions;

// Where to send the browser after Google's callback, and who signed in when it was a sign-in.
public sealed record GoogleCompletion(string Destination, Guid? UserId);
