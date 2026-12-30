using System.Text.Json;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Sms.Receive;

// The text of a message between its arrival and the moment the user's own key protects it. Answered says that the provider
// already replied to a control word. From is who sent it, and null in a message that an earlier version saved. The
// installation key encrypts it for exactly one receipt.
internal sealed record SmsPayload(string Text, int Files, bool Answered, string? From = null)
{
    public byte[] Seal(IFileVault vault, Guid receipt) =>
        vault.Seal(JsonSerializer.SerializeToUtf8Bytes(this), Name(receipt));

    public static SmsPayload Open(IFileVault vault, Guid receipt, byte[] sealedText) =>
        JsonSerializer.Deserialize<SmsPayload>(vault.Open(sealedText, Name(receipt)))
        ?? throw UserKey.Unavailable;

    private static string Name(Guid receipt) => $"sms/{receipt:N}";
}
