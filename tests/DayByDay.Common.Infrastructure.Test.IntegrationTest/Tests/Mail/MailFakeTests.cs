using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

// Regression for a flaky MailboxTests.SearchReadsHeadersOnlyAndSkipsMessagesRemovedMeanwhile. The mailbox reads message
// headers up to five at a time, so the synthetic Gmail is called from several threads at once. Its call log was a plain
// List<string>, so two simultaneous Add calls sometimes lost one (about 3 rounds in 100 when two requests arrive
// together) and the test that looked for GET /messages/gone1 failed once in a few hundred runs. The product code was
// right. The log must record every call exactly once.
public sealed class MailFakeTests
{
    [Fact]
    public async Task ARoundOfSimultaneousRequestsRecordsEveryCallExactlyOnce()
    {
        const int rounds = 3000;
        var damaged = 0;
        for (var round = 0; round < rounds; round++)
        {
            var fake = new GmailFake();
            fake.Messages["m1"] = new { id = "m1" };
            using var client = new HttpClient(fake, disposeHandler: false);
            var start = new TaskCompletionSource();
            var sends = new[] { "m1", "gone1", "m1", "gone2" }
                .Select(async id =>
                {
                    await start.Task;
                    using var request = new HttpRequestMessage(
                        HttpMethod.Get,
                        "https://gmail.googleapis.com/gmail/v1/users/me/messages/" + id
                    );
                    request.Headers.Authorization = new("Bearer", "fixture-token");
                    using var response = await client.SendAsync(request);
                })
                .ToArray();
            start.SetResult();
            await Task.WhenAll(sends.Select(send => Task.Run(() => send)));
            var calls = fake.Calls.Order().ToArray();
            if (
                !calls.SequenceEqual([
                    "GET /messages/gone1",
                    "GET /messages/gone2",
                    "GET /messages/m1",
                    "GET /messages/m1",
                ])
            )
            {
                damaged++;
            }
        }
        Assert.Equal(0, damaged);
    }
}
