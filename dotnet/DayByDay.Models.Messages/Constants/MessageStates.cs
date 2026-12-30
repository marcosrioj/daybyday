namespace DayByDay.Models.Messages.Constants;

// Where one message is. Nothing says that a message was read, because no provider can know it for SMS.
public static class MessageStates
{
    public const string Draft = "draft";

    // Waits for its time, or for the worker.
    public const string Pending = "pending";

    // The provider took it. Accepted is not delivered.
    public const string Accepted = "accepted";

    // The carrier took it.
    public const string Sent = "sent";
    public const string Delivered = "delivered";
    public const string Failed = "failed";

    // Its time passed before it could be sent.
    public const string Expired = "expired";

    // The person opted out, or their consent does not cover it.
    public const string Suppressed = "suppressed";

    // The provider's answer was lost. DayByDay looks for the message and never sends it again.
    public const string Unknown = "unknown";
    public const string Cancelled = "cancelled";
    public const string Received = "received";

    public static bool IsValid(string? state) =>
        state
            is Draft
                or Pending
                or Accepted
                or Sent
                or Delivered
                or Failed
                or Expired
                or Suppressed
                or Unknown
                or Cancelled
                or Received;
}
