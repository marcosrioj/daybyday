using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Business.Session.Users.Commands.SignInUser;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Each user's connected accounts in memory, in place of the encrypted rows of security.integrations. A grant is copied
// through JSON, so a caller never holds the stored object. The users named at the start have a Google account.
internal sealed class MemoryVault : IIntegrationVault
{
    private readonly Dictionary<(Guid User, string Provider), string> items = [];
    private readonly Lock gate = new();

    public MemoryVault(params Guid[] users)
    {
        foreach (var user in users)
        {
            var id = user.ToString("N");
            Store(user, new("google", id, id + "@example.test", "client", "refresh", [Capabilities.Tasks]));
        }
    }

    public IntegrationGrant? Peek(Guid userId, string provider)
    {
        lock (gate)
        {
            return items.TryGetValue((userId, provider), out var text)
                ? JsonSerializer.Deserialize<IntegrationGrant>(text)
                : null;
        }
    }

    public Task<IntegrationGrant?> Get(Guid userId, string provider, CancellationToken ct) =>
        Task.FromResult(Peek(userId, provider));

    private void Store(Guid userId, IntegrationGrant grant)
    {
        lock (gate)
        {
            if (
                Grants()
                    .Any(item =>
                        item.User != userId
                        && item.Grant.Provider == grant.Provider
                        && item.Grant.Subject == grant.Subject
                    )
            )
            {
                throw new ApiErrorException("integration_in_use", 409);
            }
            items[(userId, grant.Provider)] = JsonSerializer.Serialize(grant);
        }
    }

    public Task Save(Guid userId, IntegrationGrant grant, CancellationToken ct)
    {
        Store(userId, grant);
        return Task.CompletedTask;
    }

    public Task<bool> Remove(Guid userId, string provider, CancellationToken ct)
    {
        lock (gate)
        {
            return Task.FromResult(items.Remove((userId, provider)));
        }
    }

    public Task<ConnectedAccount[]> List(Guid userId, CancellationToken ct)
    {
        lock (gate)
        {
            return Task.FromResult(
                Grants()
                    .Where(item => item.User == userId)
                    .Select(item => new ConnectedAccount(item.Grant.Provider, item.Grant.Email, default))
                    .ToArray()
            );
        }
    }

    public Task<Guid[]> Users(CancellationToken ct)
    {
        lock (gate)
        {
            return Task.FromResult(items.Keys.Select(key => key.User).Distinct().ToArray());
        }
    }

    public Task<Guid[]> FindByEmail(string provider, string email, CancellationToken ct)
    {
        lock (gate)
        {
            return Task.FromResult(
                Grants()
                    .Where(item => item.Grant.Provider == provider && item.Grant.Email == email)
                    .Select(item => item.User)
                    .ToArray()
            );
        }
    }

    private IEnumerable<(Guid User, IntegrationGrant Grant)> Grants() =>
        items.Select(item => (item.Key.User, JsonSerializer.Deserialize<IntegrationGrant>(item.Value)!));
}

// The users and the sign-in rules without a database: an account seen for the first time becomes a user while sign-up is
// open.
internal sealed class FakeDirectory(bool signupOpen = true)
    : IUserDirectory,
        IRequestHandler<SignInUserCommand, Guid>
{
    private readonly Dictionary<(string Provider, string Subject), Guid> subjects = [];
    private readonly Dictionary<Guid, UserProfile> users = [];

    public int Count => users.Count;

    public Guid Add(string subject, string email, string role = UserRoles.User)
    {
        var id = Guid.NewGuid();
        subjects[("google", subject)] = id;
        users[id] = new(email, role);
        return id;
    }

    public Task<UserProfile?> Find(Guid userId, CancellationToken ct) =>
        Task.FromResult(users.GetValueOrDefault(userId));

    public Task<Guid> Handle(SignInUserCommand command, CancellationToken ct)
    {
        if (!subjects.TryGetValue((command.Provider, command.Subject), out var user))
        {
            user = signupOpen
                ? Add(command.Subject, command.Email)
                : throw new ApiErrorException("access_denied", 403);
        }
        return Task.FromResult(user);
    }
}
