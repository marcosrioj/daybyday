namespace DayByDay.Mail.Business.Message.Abstractions;

// Gmail reuses the owner's Google Tasks and Calendar grant when it includes the Gmail scopes.
public interface IGoogleMailCredentials
{
    string? Account();

    // True when the grant also includes Gmail management. Never requires a provider call.
    bool CanModify();

    ValueTask<GoogleMailAccess?> GetAccess(CancellationToken ct);
}
