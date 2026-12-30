using System.Collections.Concurrent;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// The accounts that the users connected, with what they allowed and the token that opens each one. In an installation this
// comes from the permissions that a provider granted.
internal sealed class FakeConnections
{
    private readonly ConcurrentDictionary<
        (Guid User, string Provider),
        (EmailAccount Account, string Token)
    > all = new();

    public void Connect(Guid user, string provider, string address, bool manage, string token) =>
        all[(user, provider)] = (new(address, manage), token);

    public void Disconnect(Guid user, string provider) => all.TryRemove((user, provider), out _);

    public IEmailCredentials Of(ICurrentUser user) => new Credentials(this, user);

    private sealed class Credentials(FakeConnections connections, ICurrentUser user) : IEmailCredentials
    {
        public EmailAccount? Account(string provider) =>
            connections.all.TryGetValue((user.UserId, provider), out var found) ? found.Account : null;

        public ValueTask<string?> GetAccessToken(string provider, CancellationToken ct) =>
            ValueTask.FromResult(
                connections.all.TryGetValue((user.UserId, provider), out var found) ? found.Token : null
            );
    }
}
