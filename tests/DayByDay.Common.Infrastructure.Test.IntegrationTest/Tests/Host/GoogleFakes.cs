using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Each user's Google grant in memory, in place of the encrypted rows of security.google_grants. The grant is copied
// through JSON, so a caller never holds the stored object.
internal sealed class MemoryVault : IGoogleGrantVault
{
    private readonly Dictionary<Guid, string> items = [];
    private readonly Lock gate = new();

    public GoogleCalendarGrant? Peek(Guid userId)
    {
        lock (gate)
        {
            return items.TryGetValue(userId, out var text)
                ? JsonSerializer.Deserialize<GoogleCalendarGrant>(text)
                : null;
        }
    }

    public Task<GoogleCalendarGrant?> Get(Guid userId, CancellationToken ct) => Task.FromResult(Peek(userId));

    public Task Save(Guid userId, GoogleCalendarGrant grant, CancellationToken ct)
    {
        lock (gate)
        {
            items[userId] = JsonSerializer.Serialize(grant);
        }
        return Task.CompletedTask;
    }

    public Task<bool> Remove(Guid userId, CancellationToken ct)
    {
        lock (gate)
        {
            return Task.FromResult(items.Remove(userId));
        }
    }

    public Task<Guid[]> Users(CancellationToken ct)
    {
        lock (gate)
        {
            return Task.FromResult(items.Keys.ToArray());
        }
    }
}

// The sign-in rules of the user directory without a database: the owner is pinned to the first Google subject that
// signs in, and members exist only while sign-up is open.
internal sealed class FakeDirectory(bool signupOpen = false) : IUserDirectory
{
    private readonly Dictionary<Guid, string> subjects = [];

    public bool SignupOpen => signupOpen;

    public Task<bool> OwnsSubject(Guid userId, string subject, CancellationToken ct) =>
        Task.FromResult(subjects.TryGetValue(userId, out var pinned) && pinned == subject);

    public Task<Guid> SignIn(string subject, string email, bool owner, CancellationToken ct)
    {
        if (owner)
        {
            if (subjects.TryGetValue(OwnerUser.OwnerId, out var pinned) && pinned != subject)
            {
                throw new ApiErrorException("google_consent_invalid");
            }
            subjects[OwnerUser.OwnerId] = subject;
            return Task.FromResult(OwnerUser.OwnerId);
        }
        if (!signupOpen)
        {
            throw new ApiErrorException("access_denied", 403);
        }
        var member = subjects
            .FirstOrDefault(item => item.Value == subject && item.Key != OwnerUser.OwnerId)
            .Key;
        if (member == Guid.Empty)
        {
            member = Guid.NewGuid();
            subjects[member] = subject;
        }
        return Task.FromResult(member);
    }
}
