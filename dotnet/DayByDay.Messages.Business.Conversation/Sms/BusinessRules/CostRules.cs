namespace DayByDay.Messages.Business.Conversation.Sms.BusinessRules;

// Estimates in millionths of the currency. The prices come from the settings of the installation, because they change.
internal static class CostRules
{
    public sealed record Prices(
        string Currency,
        long Outbound,
        long Carrier,
        long Inbound,
        long Number,
        long Verify
    );

    public static long Message(int segments, Prices prices) => segments * (prices.Outbound + prices.Carrier);

    // The provider's price is a negative decimal text such as -0.0166. It is without the carrier fee, which only the
    // invoice shows.
    public static long? Actual(string? price) =>
        decimal.TryParse(
            price,
            System.Globalization.NumberStyles.AllowLeadingSign
                | System.Globalization.NumberStyles.AllowDecimalPoint,
            System.Globalization.CultureInfo.InvariantCulture,
            out var amount
        )
        && Math.Abs(amount) < 1_000
            ? (long)Math.Round(Math.Abs(amount) * 1_000_000m)
            : null;
}
