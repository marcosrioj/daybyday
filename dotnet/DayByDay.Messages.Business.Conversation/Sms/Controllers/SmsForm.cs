using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Messages.Business.Conversation.Sms.Controllers;

// Copies a posted form as it came, with every field and every value, so that the check of the signature sees all of it.
internal static class SmsForm
{
    public static async Task<SmsCallback> Read(HttpRequest request, string? reference, CancellationToken ct)
    {
        var form = await request.ReadFormAsync(ct);
        return new(
            [
                .. form.SelectMany(field =>
                    field.Value.Select(value => KeyValuePair.Create(field.Key, value ?? ""))
                ),
            ],
            request.Headers.ToDictionary(
                header => header.Key,
                header => header.Value.ToString(),
                StringComparer.OrdinalIgnoreCase
            ),
            reference
        );
    }
}
