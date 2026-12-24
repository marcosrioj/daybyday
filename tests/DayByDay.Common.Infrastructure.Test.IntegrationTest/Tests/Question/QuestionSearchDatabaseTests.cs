using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Question;

// Question search over a real PostgreSQL server, which the offline tests cannot reach. It answers the same for a user whose
// questions are encrypted and for one who has no key yet.
public abstract class QuestionSearchDatabaseTests(PlanningDatabase database, bool encrypted)
{
    [Collection("planning")]
    public sealed class Encrypted(PlanningDatabase database) : QuestionSearchDatabaseTests(database, true);

    [Collection("planning")]
    public sealed class Plain(PlanningDatabase database) : QuestionSearchDatabaseTests(database, false);

    private ServiceProvider Services() =>
        new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton<ICurrentUser>(new TestUser(Guid.NewGuid()))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IUserKeys>(new TestKeys(encrypted))
            .AddSingleton<IChangeLog>(new PlanningChangeLog())
            .AddQuestionBusiness()
            .BuildServiceProvider();

    private static string Marker() => "m" + Guid.NewGuid().ToString("N")[..12];

    [PlanningFact]
    public async Task SearchIgnoringAccentsFindsQuestionsAndAnswersInBothDirections()
    {
        var marker = Marker();
        await using var services = Services();
        using var scope = services.CreateScope();
        var questions = scope.ServiceProvider.GetRequiredService<IQuestionService>();
        var none = CancellationToken.None;
        await questions.Create(new($"Reunião semanal {marker}", null, []), "web", none);
        await questions.Create(new($"Planning {marker}", "Café com a equipa, ação às nove", []), "web", none);
        await questions.Create(new($"Unrelated {marker}", "Nothing to see", []), "web", none);

        var title = await questions.List(
            $"reuniao semanal {marker}",
            null,
            false,
            0,
            10,
            none,
            ignoreAccents: true
        );
        Assert.Equal(1, title.Total);
        Assert.Equal($"Reunião semanal {marker}", title.Items[0].Question);

        var answer = await questions.List($"cafe {marker}", null, false, 0, 10, none, ignoreAccents: true);
        Assert.Equal(0, answer.Total);
        var byAnswer = await questions.List(
            "cafe com a equipa, acao",
            null,
            false,
            0,
            10,
            none,
            ignoreAccents: true
        );
        Assert.Contains(byAnswer.Items, item => item.Question == $"Planning {marker}");

        var accented = await questions.List("Reunião", null, false, 0, 10, none, ignoreAccents: true);
        Assert.Contains(accented.Items, item => item.Question == $"Reunião semanal {marker}");

        // Without the option the accents still have to match.
        var exact = await questions.List($"reuniao semanal {marker}", null, false, 0, 10, none);
        Assert.Equal(0, exact.Total);
    }

    [PlanningFact]
    public async Task ASearchFollowsEveryEditAndALiteralWildcardStaysLiteral()
    {
        var marker = Marker();
        await using var services = Services();
        using var scope = services.CreateScope();
        var questions = scope.ServiceProvider.GetRequiredService<IQuestionService>();
        var none = CancellationToken.None;
        var id = await questions.Create(new($"Lembrete {marker}", "Pagar 100%_done", []), "web", none);
        Assert.Equal(
            0,
            (await questions.List($"coração {marker}", null, false, 0, 5, none, ignoreAccents: true)).Total
        );

        var saved = await questions.Get(id, none);
        await questions.Update(
            id,
            new($"Coração {marker}", "Pagar 100%_done", [], saved.Version),
            "web",
            none
        );
        var after = await questions.List($"coracao {marker}", null, false, 0, 5, none, ignoreAccents: true);
        Assert.Equal(id, Assert.Single(after.Items).Id);
        Assert.Equal(
            0,
            (await questions.List($"lembrete {marker}", null, false, 0, 5, none, ignoreAccents: true)).Total
        );

        // A percent sign and an underscore match themselves, not any text.
        Assert.Equal(
            1,
            (await questions.List("100%_done", null, false, 0, 5, none, ignoreAccents: true)).Items.Count(
                item => item.Id == id
            )
        );
        Assert.DoesNotContain(
            (await questions.List("100x_done", null, false, 0, 5, none, ignoreAccents: true)).Items,
            item => item.Id == id
        );
    }
}
