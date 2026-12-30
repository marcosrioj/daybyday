using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// How often OpenAI may be asked for one user in a day, so that nobody can run up its cost or fill the planner by writing. The
// counts are for the user and for the writer. A second account or another provider gives nobody more of them.
internal sealed class DailyLimits(MessageCounters counters, IVariables variables, ILookupDigest digest)
{
    private const string Reading = "reading";
    private const string Sorting = "sorting_all";
    private const string SmsSorting = "sorting";
    private const string Sender = "sorting_sender";

    public sealed record Limit(string Operation, string Channel, int Used, int Most);

    // Whether one more reply may be read. It counts at once, also when OpenAI does not answer.
    public Task<bool> TakeReading(MessageStore store, DateTimeOffset now, CancellationToken ct) =>
        counters.Take(
            Reading,
            store.Subject,
            MessageCounters.Day,
            variables.Count(Variables.OpenAiRepliesDaily),
            now,
            ct
        );

    // Whether one more message may be sorted. Sender is the digest of the writer, or null for the user's own.
    public async Task<bool> TakeSorting(
        MessageStore store,
        string channel,
        string? sender,
        DateTimeOffset now,
        CancellationToken ct
    ) =>
        (
            sender == null
            || await counters.Take(
                Sender,
                MessageDigests.Subject(digest, $"{store.UserId:N}:{sender}"),
                MessageCounters.Day,
                variables.Count(Variables.OpenAiSenderDaily),
                now,
                ct
            )
        )
        && (
            channel != MessageChannels.Sms
            || await counters.Take(
                SmsSorting,
                store.Subject,
                MessageCounters.Day,
                variables.Count(Variables.OpenAiSmsSortingDaily),
                now,
                ct
            )
        )
        && await counters.Take(
            Sorting,
            store.Subject,
            MessageCounters.Day,
            variables.Count(Variables.OpenAiSortingDaily),
            now,
            ct
        );

    // What was used of each limit today.
    public async Task<Limit[]> Used(
        MessagesDbContext db,
        MessageStore store,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        async Task<Limit> Of(string operation, string channel, string kind, string variable) =>
            new(
                operation,
                channel,
                await MessageCounters.Count(db, kind, store.Subject, MessageCounters.Day, now, ct),
                variables.Count(variable)
            );
        return
        [
            await Of(MessageOperations.Replies, "", Reading, Variables.OpenAiRepliesDaily),
            await Of(MessageOperations.Sorting, "", Sorting, Variables.OpenAiSortingDaily),
            await Of(
                MessageOperations.Sorting,
                MessageChannels.Sms,
                SmsSorting,
                Variables.OpenAiSmsSortingDaily
            ),
        ];
    }
}
