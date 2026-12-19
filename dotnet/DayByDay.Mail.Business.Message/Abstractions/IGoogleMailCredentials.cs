namespace DayByDay.Mail.Business.Message.Abstractions;

// Gmail reuses the owner's Google Tasks and Calendar grant when it includes the Gmail scopes.
public interface IGoogleMailCredentials
{
    string? Account();
    ValueTask<GoogleMailAccess?> GetAccess(CancellationToken ct);
}
