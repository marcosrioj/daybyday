using System.Text.Json;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Text messages in simulation for one person, set up over HTTP the way the pages do it: an admin adds a number and assigns
// it, and the person proves their phone and chooses what it is for.
internal static class HostPhone
{
    // A time zone where it is about noon now, so that the quiet hours of a participant never hold a message of a test that
    // runs on the real clock.
    private static string Noon()
    {
        var ahead = 12 - DateTimeOffset.UtcNow.Hour;
        return ahead == 0 ? "Etc/GMT"
            : ahead > 0 ? $"Etc/GMT-{ahead}"
            : $"Etc/GMT+{-ahead}";
    }

    public static async Task Connect(BrowserHost host, BrowserHost.Browser user, Guid id)
    {
        await using (var security = PlanningDatabase.SecurityContext(host.Rows))
        {
            await security
                .Users.Where(row => row.Id == id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Role, UserRoles.Admin));
        }
        var line = await host.Json(
            user,
            "POST",
            "/api/admin/messages/sms/lines",
            new { provider = "simulated", label = "Pilot" },
            201
        );
        await host.Json(
            user,
            "PUT",
            $"/api/admin/messages/sms/lines/{line.GetString()}/assignment",
            new { userId = id, suspended = false }
        );
        // What the worker does at its first tick.
        await host.Json(user, "POST", "/api/admin/messages/sms/maintenance");
        var verification = await host.Json(
            user,
            "POST",
            "/api/messages/sms/verifications",
            new
            {
                number = "+1 416 555 0110",
                agreed = true,
                noticeVersion = SmsNotice.Version,
            },
            201
        );
        var status = await host.Json(user, "GET", "/api/messages/sms");
        var passcode = status.GetProperty("verification").GetProperty("simulatedCode").GetString();
        await host.Json(
            user,
            "POST",
            $"/api/messages/sms/verifications/{verification.GetString()}/check",
            new { code = passcode, zone = Noon() }
        );
        await host.Json(
            user,
            "PUT",
            "/api/messages/sms/settings",
            new
            {
                version = 1,
                zone = Noon(),
                quietFrom = "00:00",
                quietTo = "00:00",
                leadMinutes = 60,
                dayTime = "09:00",
                senderName = "Ana Sample",
                reminders = true,
                commands = true,
                forwarding = true,
                previews = true,
                paused = false,
                noticeVersion = SmsNotice.Version,
            }
        );
    }

    // The people of their text messages.
    public static async Task<JsonElement[]> People(BrowserHost host, BrowserHost.Browser user) =>
        [.. (await host.Json(user, "GET", "/api/messages/sms")).GetProperty("participants").EnumerateArray()];
}
