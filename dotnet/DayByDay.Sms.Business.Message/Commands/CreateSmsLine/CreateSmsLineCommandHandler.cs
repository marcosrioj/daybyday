using System.Globalization;
using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.CreateSmsLine;

// Writes down a number that an admin already bought and set up at the provider. DayByDay buys, changes and releases none.
// A new number is unverified, so nothing real is sent from it before an admin records its registration and its opt-outs.
internal sealed class CreateSmsLineCommandHandler(
    IDbContextFactory<SmsDbContext> factory,
    SmsAudit audit,
    TimeProvider clock
) : IRequestHandler<CreateSmsLineCommand, Guid>
{
    // The first digits of the fictional numbers that simulation uses, with 0100 to 0199 after them.
    private const string Fictional = "+160455501";

    public async Task<Guid> Handle(CreateSmsLineCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var label = LineRules.Label(request.Label);
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var simulated = request.Provider switch
        {
            LineEntry.Simulated => true,
            LineEntry.Twilio => false,
            _ => throw LineRules.Rejected("provider", "Use twilio or simulated."),
        };
        var number = simulated ? await Free(db, ct) : Read(request.Number, now);
        var phoneSid = simulated
            ? "PN" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))
            : LineRules.PhoneSid(request.PhoneSid);
        var serviceSid =
            simulated && request.ServiceSid == null
                ? LineRules.SimulatedService
                : LineRules.ServiceSid(request.ServiceSid);
        if (await db.Lines.AnyAsync(row => row.Phone == number || row.PhoneSid == phoneSid, ct))
        {
            throw new ApiErrorException("sms_line_exists", 409);
        }
        var id = Guid.NewGuid();
        db.Lines.Add(
            new()
            {
                Id = id,
                Provider = request.Provider,
                Label = label,
                Phone = number,
                PhoneSid = phoneSid,
                ServiceSid = serviceSid,
                Country = PhoneRules.Canada,
                Status = LineEntry.Active,
                Generation = 1,
                Registration = simulated ? LineEntry.NotRequired : LineEntry.Unverified,
                RegistrationReference = simulated ? "Simulation" : "",
                OptOutReady = simulated,
                Version = 1,
                CreatedUtc = now,
                UpdatedUtc = now,
            }
        );
        await db.SaveChangesAsync(ct);
        await audit.Record(
            "sms_line_create",
            id,
            new FieldChange("Number", null, PhoneRules.Mask(number)),
            new FieldChange("Provider", null, request.Provider),
            new FieldChange("Label", null, label)
        );
        return id;
    }

    private static string Read(string? raw, DateTimeOffset now)
    {
        var number = PhoneRules.Normalize(raw);
        return
            PhoneRules.Country(number, DateOnly.FromDateTime(now.UtcDateTime)) == PhoneRules.Canada
            && !PhoneRules.IsFictional(number!)
            ? number!
            : throw LineRules.Rejected("number", "Use the Canadian number as the provider shows it.");
    }

    private static async Task<string> Free(SmsDbContext db, CancellationToken ct)
    {
        var used = await db
            .Lines.Where(row => row.Phone.StartsWith(Fictional))
            .Select(row => row.Phone)
            .ToArrayAsync(ct);
        return Enumerable
            .Range(0, 100)
            .Select(index => Fictional + index.ToString("00", CultureInfo.InvariantCulture))
            .FirstOrDefault(number => !used.Contains(number))
            ?? throw new ApiErrorException("sms_line_exists", 409);
    }
}
