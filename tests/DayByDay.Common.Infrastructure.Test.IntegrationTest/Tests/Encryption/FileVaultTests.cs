using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Encryption;
using DayByDay.Security.Business.Session.Users;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;

public sealed class FileVaultTests
{
    private const string Name = "backups/one/two/backup.daybyday.json";
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("The spare key is under the pot.");

    private static FileVault Vault(byte fill = 0) =>
        new(GrantCipher.For(Convert.ToBase64String(Enumerable.Repeat(fill, 32).ToArray())));

    private static void Refused(Action open)
    {
        var error = Assert.Throws<ApiErrorException>(open);
        Assert.Equal(("encryption_unavailable", 503), (error.Message, error.Status));
    }

    [Fact]
    public void AFileOpensUnderItsNameAndSaysWhatItIsWithoutShowingItsContent()
    {
        var file = Vault().Seal(Content, Name);
        Assert.True(Vault().IsSealed(file));
        Assert.Equal(Content, Vault().Open(file, Name));
        Assert.StartsWith("daybyday sealed file 1\n", Encoding.Latin1.GetString(file));
        Assert.Equal(-1, file.AsSpan().IndexOf(Content));
        Assert.NotEqual(file, Vault().Seal(Content, Name));
    }

    [Fact]
    public void AFileOpensNeitherUnderAnotherNameNorWithAnotherInstallationKey()
    {
        var file = Vault().Seal(Content, Name);
        Refused(() => Vault().Open(file, "backups/other/two/backup.daybyday.json"));
        Refused(() => Vault(1).Open(file, Name));
        Refused(() => new FileVault(GrantCipher.For(null)).Open(file, Name));
        Refused(() => new FileVault(GrantCipher.For(null)).Seal(Content, Name));
        Refused(() => new FileVault(GrantCipher.For("not a key")).Seal(Content, Name));
    }

    [Fact]
    public void AChangedShortenedOrPlainFileIsRefused()
    {
        var file = Vault().Seal(Content, Name);
        for (var index = 0; index < file.Length; index++)
        {
            var changed = file.ToArray();
            changed[index] ^= 1;
            Refused(() => Vault().Open(changed, Name));
            Refused(() => Vault().Open(file[..index], Name));
        }
        Assert.False(Vault().IsSealed(Content));
        Refused(() => Vault().Open(Content, Name));
    }
}
