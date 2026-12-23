using MediatR;

namespace DayByDay.Security.Business.Session.Users.Commands.SignInUser;

// Records a sign-in with an account its provider has verified, and answers the user ID. An account seen for the first
// time creates a user. A disabled user, a newcomer while sign-up is closed and an email that belongs to someone else are
// refused.
internal sealed record SignInUserCommand(string Provider, string Subject, string Email) : IRequest<Guid>;
