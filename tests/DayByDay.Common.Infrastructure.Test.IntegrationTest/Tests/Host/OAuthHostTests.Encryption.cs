using System.Net;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// The calls of an assistant around a new key of its user, on the real pipeline and database.
public sealed partial class OAuthHostTests
{
    private Task<HttpResponseMessage> SaveBox(Guid user, string token, int box) =>
        Send(
            MachineHost,
            McpAddress.Path(user),
            HttpMethod.Post,
            Rpc(
                Tools,
                new
                {
                    name = "question_create",
                    arguments = new
                    {
                        entry = new
                        {
                            question = $"Where is box {box}?",
                            answer = $"On shelf {box}.",
                            tags = Array.Empty<string>(),
                        },
                        detail = "The user said where.",
                    },
                }
            ),
            token
        );

    // Enough text for a new key to take longer than several calls.
    private async Task Fill(Guid user)
    {
        await using var db = PlanningDatabase.KnowledgeContext(database.Source!);
        db.UserScope = user;
        var key = await As(user, services => services.GetRequiredService<IUserKeys>().Get(user, default));
        foreach (var index in Enumerable.Range(0, 2_000))
        {
            var row = new QuestionEntry
            {
                Id = Guid.NewGuid(),
                UserId = user,
                Question = $"Question {index}?",
                Answer = new string('a', 500),
                Version = 1,
                CreatedUtc = DateTimeOffset.UnixEpoch,
                UpdatedUtc = DateTimeOffset.UnixEpoch,
                Source = "web",
            };
            key.Seal(row);
            db.Questions.Add(row);
        }
        await db.SaveChangesAsync();
    }

    [PlanningFact]
    public async Task AnAssistantThatWritesDuringANewKeyIsToldToWaitAndLosesNothing()
    {
        const int workers = 4;
        const int boxes = 20;
        var user = Guid.NewGuid();
        var token = await AccessTokenFor(user, McpScopes.KnowledgeRead, McpScopes.KnowledgeWrite);
        await Fill(user);

        using (await app.Services.GetRequiredService<IUserWork>().Pause(user, default))
        {
            using var held = await SaveBox(user, token, 0);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, held.StatusCode);
            Assert.Contains("changing their encryption key", await held.Content.ReadAsStringAsync());
        }

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writing = Enumerable
            .Range(0, workers)
            .Select(async worker =>
            {
                for (var box = worker; box < boxes; box += workers)
                {
                    using var response = await SaveBox(user, token, box);
                    if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
                    {
                        // The same call again, as the answer says.
                        await Task.Delay(200);
                        box -= workers;
                        continue;
                    }
                    var text = await response.Content.ReadAsStringAsync();
                    Assert.True(response.IsSuccessStatusCode && !text.Contains("\"isError\":true"), text);
                    started.TrySetResult();
                }
            })
            .ToArray();
        await started.Task;
        Assert.True(
            await As(user, services => services.GetRequiredService<IEncryptionService>().ChangeKey(default))
        );
        await Task.WhenAll(writing);

        // Reading a text that was written with the earlier key after the change would fail.
        var log = await As(user, services =>
            services
                .GetRequiredService<IActivityService>()
                .List(0, 100, null, "question_create", null, null, default)
        );
        Assert.Equal(boxes, log.Items.Count(item => item.Detail == "The user said where."));
        var page = await As(user, services =>
            services.GetRequiredService<IQuestionService>().List("box", null, false, 0, 100, default)
        );
        Assert.Equal(
            Enumerable.Range(0, boxes).Select(box => ($"Where is box {box}?", $"On shelf {box}.")).Order(),
            page.Items.Select(item => (item.Question, item.Answer!)).Order()
        );
    }
}
