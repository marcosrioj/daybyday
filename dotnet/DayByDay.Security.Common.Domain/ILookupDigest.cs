namespace DayByDay.Security.Common.Domain;

// A digest of a value that has to be found again without opening the text of a user, such as the phone that sent a message.
// It is made with the installation key, so a copy of the database confirms no guess about what was digested. Each purpose
// has digests of its own, which match those of no other purpose.
public interface ILookupDigest
{
    // 64 lower-case hexadecimal characters. Throws encryption_unavailable (503) without the installation key.
    string Of(string value, string purpose);
}
