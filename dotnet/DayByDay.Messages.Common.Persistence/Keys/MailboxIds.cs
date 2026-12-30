using System.Security.Cryptography;
using System.Text;

namespace DayByDay.Messages.Common.Persistence.Keys;

// The ID of a mailbox follows from its user, its provider and its address. So it is the same after the user connects the
// address again, and it can be named before anything of the mailbox is saved.
public static class MailboxIds
{
    public static Guid Of(Guid user, string provider, string address)
    {
        var name = $"{user:N}\n{provider}\n{address.Trim().ToLowerInvariant()}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(name)).AsSpan(0, 16).ToArray();
        // RFC 9562, version 8: an ID that its owner makes in a way of their own.
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}
