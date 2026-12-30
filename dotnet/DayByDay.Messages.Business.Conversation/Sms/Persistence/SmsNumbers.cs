using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Persistence;

// Reads a phone number that a person typed, for themselves or for a participant. It has to be a Canadian one, and it can
// never be a service number, because two of those would answer each other for ever.
internal sealed class SmsNumbers(SmsPolicy policy, TimeProvider clock)
{
    public async Task<string> Read(MessagesDbContext db, string? raw, CancellationToken ct)
    {
        if (policy.Provider == null)
        {
            throw new ApiErrorException("sms_disabled", 409);
        }
        var number = PhoneRules.Normalize(raw);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (number == null || !policy.CoversCountry(PhoneRules.Country(number, today)))
        {
            throw Rejected("Use a Canadian mobile number, such as +1 604 555 0142.");
        }
        if (PhoneRules.IsFictional(number) != policy.Simulated)
        {
            throw Rejected(
                policy.Simulated
                    ? "Simulation takes only fictional numbers: any Canadian area code, 555 and 0100 to 0199."
                    : "This number is kept for fiction and reaches no phone."
            );
        }
        return await db.Lines.AnyAsync(row => row.Phone == number, ct)
            ? throw Rejected("This is a service number of DayByDay. Use the number of a person.")
            : number;
    }

    private static ApiErrorException Rejected(string reason) =>
        ApiErrorException.Rejected("sms_number_invalid", "number", reason);
}
