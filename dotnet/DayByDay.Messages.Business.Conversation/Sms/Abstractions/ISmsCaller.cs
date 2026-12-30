namespace DayByDay.Messages.Business.Conversation.Sms.Abstractions;

// What the host knows about the person who makes a request, for the limits on verification codes and for changes that need
// a recent sign-in.
public interface ISmsCaller
{
    // The address the request came from, or null for work without a request.
    string? Address { get; }

    // When the person signed in, or null for a request that has no browser session.
    DateTimeOffset? SignedInUtc { get; }
}
