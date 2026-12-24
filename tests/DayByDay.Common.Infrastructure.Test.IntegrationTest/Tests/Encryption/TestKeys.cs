using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Security.Business.Session.Encryption;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;

// The keys of the users in a test that makes no account for them. Every user has a key of their own, or nobody has one, as
// in an installation from before encryption.
internal sealed class TestKeys(bool encrypted) : IUserKeys
{
    public static readonly TestKeys Encrypted = new(true);
    public static readonly TestKeys None = new(false);

    // Encrypts files with a synthetic installation key.
    public static readonly IFileVault Files = new FileVault(
        GrantCipher.For(Convert.ToBase64String(new byte[32]))
    );

    public static UserKey Of(Guid user) => new(user, SHA256.HashData(user.ToByteArray()));

    public Task<UserKey?> Get(Guid userId, CancellationToken ct) =>
        Task.FromResult(encrypted ? Of(userId) : null);

    // The keys that the accounts of a database have, opened with the installation key of the tests or another one.
    public static UserKeys Stored(NpgsqlDataSource source, string? installation = null) =>
        new(
            new Contexts(source),
            installation == null ? GrantCipher.FromEnvironment() : GrantCipher.For(installation)
        );

    private sealed class Contexts(NpgsqlDataSource source) : IDbContextFactory<SecurityDbContext>
    {
        public SecurityDbContext CreateDbContext() => PlanningDatabase.SecurityContext(source);
    }
}
