namespace DayByDay.Sms.Business.Message.Abstractions;

// What the provider reports. Both throw access_denied for a request that the provider did not sign.
public interface ISmsWebhookService
{
    Task<bool> Receive(SmsCallback callback, CancellationToken ct);
    Task<bool> Report(SmsCallback callback, CancellationToken ct);
}
