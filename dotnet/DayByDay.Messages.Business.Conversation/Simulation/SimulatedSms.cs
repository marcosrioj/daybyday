using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.Entities;

namespace DayByDay.Messages.Business.Conversation.Simulation;

// A provider that contacts nobody. It has no address and no HTTP client. The last two digits of a fictional number decide
// what happens to a message, so that every outcome can be tried, and the ID of a message holds all that a later look at it
// needs. The guide of the integration lists the numbers.
internal sealed class SimulatedSms(SmsPolicy policy, TimeProvider clock) : ISmsProvider, IPhoneVerifier
{
    public const string AccountId = "AC00000000000000000000000000000000";

    // The code that verifies any phone here. The page shows it, because no message arrives.
    public const string Code = "246810";

    private const string InvalidNumber = "90";
    private const string OptedOut = "91";
    private const string Busy = "92";
    private const string Unreachable = "93";
    private const string Filtered = "94";
    private const string LostAnswer = "95";
    private const string LostMessage = "96";
    private const string NoReceipt = "97";

    private static readonly TimeSpan ToSent = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ToEnd = TimeSpan.FromSeconds(8);

    public string Name => LineEntry.Simulated;
    public string? Account => AccountId;

    public Task<SendResult> Send(OutboundSms message) =>
        Task.FromResult<SendResult>(
            message.To[^2..] switch
            {
                InvalidNumber => new SendResult.Refused(21211, Retry: false),
                OptedOut => new SendResult.Refused(21610, Retry: false),
                Busy => new SendResult.Refused(20429, Retry: true),
                LostAnswer or LostMessage => new SendResult.Uncertain(),
                _ => new SendResult.Accepted(new(Id(message), StatusRules.Accepted)),
            }
        );

    public Task<SmsReport?> Fetch(string messageId) =>
        Task.FromResult(IsOwn(messageId) ? Report(messageId) : null);

    public Task<SmsReport[]> Find(OutboundSms message, DateTimeOffset since) =>
        Task.FromResult<SmsReport[]>(message.To.EndsWith(LostAnswer) ? [Report(Id(message))] : []);

    public Task<InboundSms[]> Received(string number, DateTimeOffset since) =>
        Task.FromResult<InboundSms[]>([]);

    public Task<VerificationStart> Start(string number, string language) =>
        Task.FromResult(new VerificationStart("VE" + Digest(number)[..32], null));

    public Task<VerificationCheck> Check(string reference, string number, string code) =>
        Task.FromResult(
            reference != "VE" + Digest(number)[..32] ? VerificationCheck.Ended
            : code == Code ? VerificationCheck.Approved
            : VerificationCheck.Wrong
        );

    // SM, the ending of the number, the second it was sent, the segments and part of the reference.
    private string Id(OutboundSms message) =>
        "SM"
        + message.To[^2..]
        + clock.GetUtcNow().ToUnixTimeSeconds().ToString("x8", CultureInfo.InvariantCulture)
        + Math.Min(SegmentRules.Measure(message.Text).Segments, 15)
            .ToString("x1", CultureInfo.InvariantCulture)
        + message.Reference[..21];

    private static bool IsOwn(string id) => id.Length == 34 && id.StartsWith("SM", StringComparison.Ordinal);

    private SmsReport Report(string id)
    {
        var sent = DateTimeOffset.FromUnixTimeSeconds(
            long.Parse(id.AsSpan(4, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
        );
        var age = clock.GetUtcNow() - sent;
        var (status, error) =
            age < ToSent ? (StatusRules.Accepted, (int?)null)
            : age < ToEnd ? (StatusRules.Sent, null)
            : id.Substring(2, 2) switch
            {
                Unreachable => (StatusRules.Undelivered, 30003),
                Filtered => (StatusRules.Undelivered, 30007),
                NoReceipt => (StatusRules.Sent, null),
                _ => (StatusRules.Delivered, null),
            };
        if (!StatusRules.IsFinal(status))
        {
            return new(id, status, error);
        }
        // The price comes with the end, as if the invoice were what the settings expect.
        var segments = int.Parse(id.AsSpan(12, 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var prices = policy.Prices;
        return new(id, status, error, segments, segments * prices.Outbound, prices.Currency);
    }

    private static string Digest(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
