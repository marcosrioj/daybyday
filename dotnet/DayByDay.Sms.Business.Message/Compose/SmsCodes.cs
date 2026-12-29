using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Compose;

// Takes the reply codes out of texts that are shown. A code works only from the phone that got it, and still no page and no
// assistant needs to see one.
internal static class SmsCodes
{
    public static async Task<string[]> Hide(
        SmsStore store,
        SmsDbContext db,
        IReadOnlyList<string> texts,
        string instead,
        CancellationToken ct
    )
    {
        // Other words can have the form of a code, such as a postal code. Only one that DayByDay gave out is hidden.
        var digests = texts
            .SelectMany(CodeRules.Find)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(code => store.Code(code), StringComparer.Ordinal);
        if (digests.Count == 0)
        {
            return [.. texts];
        }
        var known = await db
            .Codes.Where(row => digests.Keys.Contains(row.Digest))
            .Select(row => row.Digest)
            .Distinct()
            .ToArrayAsync(ct);
        var codes = known.Select(digest => digests[digest]).ToHashSet(StringComparer.Ordinal);
        return [.. texts.Select(text => CodeRules.Hide(text, codes.Contains, instead))];
    }
}
