using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;

public sealed class UserKeyTests
{
    private const string Field = "question.answer";
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Row = Guid.NewGuid();
    private static readonly UserKey Key = new(User, Secret(1));

    private static byte[] Secret(byte value) => Enumerable.Repeat(value, UserKey.Size).ToArray();

    private static void Refused(Func<string?> open)
    {
        var error = Assert.Throws<ApiErrorException>(() => open());
        Assert.Equal(("encryption_unavailable", 503), (error.Message, error.Status));
    }

    [Theory]
    [InlineData("Yes.")]
    [InlineData("The spare key is under the pot.")]
    [InlineData("Café, naïve and 日本語 🙂\nsecond line\ttab")]
    public void ATextOpensWithTheKeyThatSealedItAndNothingOfItIsStored(string text)
    {
        var stored = Key.Seal(text, Row, Field);
        Assert.Equal(text, Key.Open(stored, Row, Field));
        var bytes = Convert.FromBase64String(stored);
        Assert.Equal(1, bytes[0]);
        Assert.Equal(-1, bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)));
        // The same text never looks the same twice, so a copy does not show which answers are equal.
        Assert.NotEqual(stored, Key.Seal(text, Row, Field));
    }

    [Fact]
    public void AnEmptyTextStaysEmptySoOpenQuestionsCanBeCounted()
    {
        Assert.Null(Key.Seal((string?)null, Row, Field));
        Assert.Equal("", Key.Seal("", Row, Field));
        Assert.Null(Key.Open((string?)null, Row, Field));
        Assert.Equal("", Key.Open("", Row, Field));
    }

    // Someone who can write to the database moves a sealed text: to another user, another record or another field.
    [Fact]
    public void ASealedTextOpensNowhereElse()
    {
        var stored = Key.Seal("The spare key is under the pot.", Row, Field);
        Refused(() => new UserKey(Guid.NewGuid(), Secret(1)).Open(stored, Row, Field));
        Refused(() => new UserKey(User, Secret(2)).Open(stored, Row, Field));
        Refused(() => Key.Open(stored, Guid.NewGuid(), Field));
        Refused(() => Key.Open(stored, Row, "question.question"));
    }

    [Fact]
    public void AChangedOrShortenedTextIsRefused()
    {
        var bytes = Convert.FromBase64String(Key.Seal("The spare key is under the pot.", Row, Field));
        for (var index = 0; index < bytes.Length; index++)
        {
            var changed = bytes.ToArray();
            changed[index] ^= 1;
            Refused(() => Key.Open(Convert.ToBase64String(changed), Row, Field));
            Refused(() => Key.Open(Convert.ToBase64String(bytes[..Math.Max(1, index)]), Row, Field));
        }
    }

    // A plain text in the place of a sealed one would let an answer be planted that nobody wrote.
    [Theory]
    [InlineData("The spare key is under the pot.")]
    [InlineData("abcd")]
    [InlineData("AQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEB")]
    public void APlainTextIsRefusedOnceThereIsAKey(string text) => Refused(() => Key.Open(text, Row, Field));

    [Fact]
    public void ADigestIsStableForOneKeyAndCannotBeMadeWithoutIt()
    {
        var plain = Convert.ToHexString(SHA256.HashData("Yes"u8));
        var digest = Key.Digest("Yes", Field);
        Assert.Equal(digest, new UserKey(User, Secret(1)).Digest("Yes", Field));
        Assert.Equal(plain.Length, digest.Length);
        Assert.NotEqual(plain, digest);
        Assert.NotEqual(digest, Key.Digest("No", Field));
        Assert.NotEqual(digest, Key.Digest("Yes", "question.question"));
        Assert.NotEqual(digest, new UserKey(User, Secret(2)).Digest("Yes", Field));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(33)]
    public void AKeyHasExactly32Bytes(int size) =>
        Assert.Throws<ArgumentException>(() => new UserKey(User, new byte[size]));
}
