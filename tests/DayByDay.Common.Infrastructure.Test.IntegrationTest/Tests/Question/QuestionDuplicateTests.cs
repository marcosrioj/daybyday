using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Question;

// The same question is kept once, however it was typed and however many requests ask for it, also when the database cannot
// read it.
public abstract class QuestionDuplicateTests(PlanningDatabase database, bool encrypted) : IAsyncDisposable
{
    [Collection("planning")]
    public sealed class Encrypted(PlanningDatabase database) : QuestionDuplicateTests(database, true);

    [Collection("planning")]
    public sealed class Plain(PlanningDatabase database) : QuestionDuplicateTests(database, false);

    private static readonly CancellationToken None = CancellationToken.None;
    private readonly PlanningChangeLog log = new();
    private readonly List<ServiceProvider> built = [];

    private ServiceProvider Services(UserLimits? limits = null)
    {
        var services = new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton<ICurrentUser>(new TestUser(Guid.NewGuid()))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IUserKeys>(new TestKeys(encrypted))
            .AddSingleton<IChangeLog>(log)
            .AddQuestionBusiness();
        if (limits != null)
        {
            services.AddSingleton(limits);
        }
        var provider = services.BuildServiceProvider();
        built.Add(provider);
        return provider;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var provider in built)
        {
            await provider.DisposeAsync();
        }
    }

    // Each request has its own scope, response and operation.
    private static async Task<(T Value, DefaultHttpContext Http)> Request<T>(
        ServiceProvider services,
        Func<IServiceProvider, Task<T>> use
    )
    {
        using var scope = services.CreateScope();
        var http = new DefaultHttpContext();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = http;
        return (await use(scope.ServiceProvider), http);
    }

    private static Task<(Guid Value, DefaultHttpContext Http)> Create(
        ServiceProvider services,
        string question,
        string? answer = null
    ) =>
        Request(services, provider =>
            provider.GetRequiredService<IQuestionService>().Create(new(question, answer, []), "mcp", None)
        );

    private static async Task<QuestionPageDto> All(ServiceProvider services) =>
        (
            await Request(services, provider =>
                provider.GetRequiredService<IQuestionService>().List(null, null, false, 0, 50, None)
            )
        ).Value;

    [PlanningFact]
    public async Task CaseAccentsAndRepeatedSpacesDoNotMakeAnotherQuestion()
    {
        var services = Services();
        var (id, first) = await Create(services, "Qual é o melhor horário?", "De manhã.");
        Assert.False(first.Response.Headers.ContainsKey(ExistingRecord.Header));

        foreach (
            var same in new[]
            {
                "Qual é o melhor horário?",
                "QUAL É O MELHOR HORÁRIO?",
                "qual e o melhor horario?",
                "  Qual  é\to melhor\nhora\u0301rio? ",
            }
        )
        {
            var (found, http) = await Create(services, same, "Another answer.");
            Assert.Equal(id, found);
            Assert.Equal("true", http.Response.Headers[ExistingRecord.Header]);
            Assert.Equal(id, http.Items[ExistingRecord.Key]);
            Assert.False(http.Response.Headers.ContainsKey(Batch.OperationHeader));
        }
        // Nothing was changed either: the answer and the version are those of the first request.
        var saved = Assert.Single((await All(services)).Items);
        Assert.Equal(("De manhã.", 1), (saved.Answer, saved.Version));
        Assert.Single(log.Entries, entry => entry.Action == "question_create");
    }

    // An accent that was typed apart is one letter with it, and a letter without a pair in the table is compared as it is.
    [PlanningTheory]
    [InlineData("Onde esta\u0301 a chave?", "Onde esta\u0301 a chave?")]
    [InlineData("Onde esta\u0301 a chave?", "onde está a chave?")]
    [InlineData("Onde esta\u0301 a chave?", "ONDE ESTA A CHAVE?")]
    [InlineData("ΠΟΥ ΕΙΝΑΙ ΤΟ ΚΛΕΙΔΙ ΤΗΣ;", "ΠΟΥ ΕΙΝΑΙ ΤΟ ΚΛΕΙΔΙ ΤΗΣ;")]
    [InlineData("ΠΟΥ ΕΙΝΑΙ ΤΟ ΚΛΕΙΔΙ ΤΗΣ;", "που ειναι το κλειδι της;")]
    [InlineData("İstanbul nerede?", "İstanbul nerede?")]
    [InlineData("鍵はどこですか？", "鍵はどこですか？")]
    public async Task ATextInAnyFormAndLanguageIsRecognized(string saved, string again)
    {
        var services = Services();
        var (id, _) = await Create(services, saved);
        Assert.Equal(id, (await Create(services, again)).Value);
    }

    [PlanningFact]
    public async Task DifferentWordsAndWildcardsAreOtherQuestions()
    {
        var services = Services();
        var ids = new HashSet<Guid>();
        foreach (
            var question in new[]
            {
                "Pay 100% now?",
                "Pay 100 now?",
                "Pay 100% right now?",
                "Pay 100% now",
                "Pay_100% now?",
                "Pay!100% now?",
                "%",
                "_",
            }
        )
        {
            ids.Add((await Create(services, question)).Value);
        }
        Assert.Equal(8, ids.Count);
        // Another user has questions of their own.
        Assert.DoesNotContain((await Create(Services(), "Pay 100% now?")).Value, ids);
    }

    [PlanningFact]
    public async Task ManyRequestsAtOnceMakeOneQuestion()
    {
        var services = Services();
        var start = new TaskCompletionSource();
        var all = Enumerable
            .Range(0, 12)
            .Select(index =>
                Task.Run(async () =>
                {
                    await start.Task;
                    return await Create(
                        services,
                        index % 2 == 0 ? "Onde está a chave?" : "ONDE ESTA A CHAVE?"
                    );
                })
            )
            .ToArray();
        start.SetResult();
        var results = await Task.WhenAll(all);
        Assert.Single(results.Select(result => result.Value).Distinct());
        Assert.Equal(
            11,
            results.Count(result => result.Http.Response.Headers.ContainsKey(ExistingRecord.Header))
        );
        Assert.Equal(1, (await All(services)).Total);
    }

    [PlanningFact]
    public async Task ABatchNamesTheItemsThatWereAlreadyThere()
    {
        var services = Services();
        var (saved, _) = await Create(services, "Coffee or tea?");
        var (results, _) = await Request(services, provider =>
            provider
                .GetRequiredService<IQuestionService>()
                .CreateBatch(
                    [
                        new(new("coffee  OR tea?", null, [])),
                        new(new("Window or aisle?", null, [])),
                        new(new("window or aisle?", null, [])),
                        new(new("", null, [])),
                    ],
                    "mcp",
                    None
                )
        );
        Assert.Equal([true, null, true, null], results.Select(result => result.Existing));
        Assert.Equal([null, 1, null, null], results.Select(result => result.Version));
        Assert.Equal([true, true, true, false], results.Select(result => result.Ok));
        Assert.Equal(saved, results[0].Id);
        Assert.Equal(results[1].Id, results[2].Id);
        Assert.Equal(2, (await All(services)).Total);
    }

    [PlanningFact]
    public async Task ARepeatedQuestionIsFoundAlsoAtTheLimit()
    {
        var services = Services(new UserLimits { Questions = 1 });
        var (id, _) = await Create(services, "Only one?");
        Assert.Equal(id, (await Create(services, "ONLY one?")).Value);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => Create(services, "A second one?"));
        Assert.Equal("question_limit", error.Message);
    }

    [PlanningFact]
    public async Task AnUndoneOrDeletedQuestionNeverBlocksANewOne()
    {
        var services = Services();
        var (first, _) = await Create(services, "Which gate?");
        // The repeated request changed nothing, so the undo still takes back the create.
        await Create(services, "which gate?");
        await Request(services, provider =>
            provider.GetRequiredService<IQuestionHistoryService>().Undo(first, null, None)
        );
        var (second, http) = await Create(services, "Which gate?");
        Assert.NotEqual(first, second);
        Assert.False(http.Response.Headers.ContainsKey(ExistingRecord.Header));

        await Request(services, provider =>
            provider.GetRequiredService<IQuestionService>().Delete(second, 1, None)
        );
        Assert.NotEqual(second, (await Create(services, "Which gate?")).Value);
    }

    [PlanningFact]
    public async Task ACurrentTextCountsAndNotAnEarlierOne()
    {
        var services = Services();
        var (id, _) = await Create(services, "Old words?");
        await Request(services, provider =>
            provider
                .GetRequiredService<IQuestionService>()
                .Update(id, new("New words?", null, [], 1), "web", None)
        );
        Assert.Equal(id, (await Create(services, "new words?")).Value);
        Assert.NotEqual(id, (await Create(services, "old words?")).Value);
    }
}
