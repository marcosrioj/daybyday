using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;

namespace DayByDay.Sms.Business.Message.Persistence;

// Adds a record of consent or of its end. The caller saves.
internal sealed class SmsConsents(SmsStore store, TimeProvider clock)
{
    // What an account holder chooses for their own phone.
    public static readonly string[] Choices =
    [
        SmsPurposes.Reminders,
        SmsPurposes.Commands,
        SmsPurposes.Forwarding,
        SmsPurposes.Previews,
    ];

    // A person agrees to the text that they saw. After it changed they read it again.
    public static void CheckNotice(string? version)
    {
        if (version != SmsNotice.Version)
        {
            throw new ApiErrorException("sms_notice_changed", 409);
        }
    }

    // The phone of the account holder is not connected any more, so nothing that they chose for it counts.
    public async Task End(SmsDbContext db, LineEntry line, string recipient, CancellationToken ct)
    {
        foreach (var purpose in Choices)
        {
            if (await store.Latest(db, line, recipient, purpose, ct) is { Granted: true })
            {
                Choose(db, line, recipient, purpose, false);
            }
        }
    }

    // What the account holder chose on the page, now.
    public void Choose(SmsDbContext db, LineEntry? line, string recipient, string purpose, bool granted)
    {
        var now = clock.GetUtcNow();
        db.Consents.Add(
            new()
            {
                Id = Guid.NewGuid(),
                UserId = db.UserScope,
                Recipient = recipient,
                LineId = line?.Id,
                Generation = line?.Generation ?? 0,
                Purpose = purpose,
                Granted = granted,
                Method = ConsentEntry.Web,
                Notice = SmsNotice.Version,
                ObtainedUtc = now,
                RecordedUtc = now,
            }
        );
    }
}
