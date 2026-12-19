using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Assistant.Business.ChatGpt.OpenAi;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.ChatGpt;

public sealed class ChatGptParsingTests
{
    private static string Event(object data) => "data: " + JsonSerializer.Serialize(data) + "\n\n";

    private static object Message(string text) =>
        new
        {
            type = "message",
            role = "assistant",
            content = new[] { new { type = "output_text", text } },
        };

    private static string Completed(params object[] output) =>
        Event(
            new
            {
                type = "response.completed",
                response = new
                {
                    status = "completed",
                    error = (object?)null,
                    output,
                },
            }
        );

    [Fact]
    public void OnlyACompletedResponseWithOneJsonObjectSucceeds()
    {
        var streamed =
            Event(new { type = "response.output_text.delta", delta = "{" })
            + Event(new { type = "response.output_item.done", item = new { type = "reasoning" } })
            + Event(new { type = "response.output_item.done", item = Message("""{"decision":"ignore"}""") })
            + Event(
                new
                {
                    type = "response.completed",
                    response = new { status = "completed", output = Array.Empty<object>() },
                }
            );
        Assert.Equal("""{"decision":"ignore"}""", ChatGptResponses.Parse(streamed));
        Assert.Equal(
            """{"a":1}""",
            ChatGptResponses.Parse(
                Completed(new { type = "reasoning" }, Message("""{"a":1}""")).TrimEnd('\n')
            )
        );

        (string Events, string Code)[] failures =
        [
            ("", "chatgpt_outcome_unknown"),
            (Event(new { type = "response.output_text.delta", delta = "{}" }), "chatgpt_outcome_unknown"),
            ("data: {not json\n\n", "chatgpt_outcome_unknown"),
            (Event(new { type = "response.incomplete" }), "chatgpt_incomplete"),
            (Event(new { type = "response.refusal.done" }), "chatgpt_refused"),
            (
                Event(
                    new
                    {
                        type = "response.failed",
                        response = new { error = new { code = "subscription_sharing_usage_limit_exceeded" } },
                    }
                ),
                "chatgpt_quota"
            ),
            (Event(new { type = "error", code = "server_error" }), "chatgpt_failed"),
            (Completed(Message("[1]")), "chatgpt_invalid_output"),
            (Completed(Message("not json")), "chatgpt_invalid_output"),
            (Completed(Message("{}"), Message("{}")), "chatgpt_invalid_output"),
            (Completed(), "chatgpt_invalid_output"),
        ];
        foreach (var (events, code) in failures)
        {
            Assert.Equal(
                code,
                Assert.Throws<ApiErrorException>(() => ChatGptResponses.Parse(events)).Message
            );
        }
    }

    [Fact]
    public void CatalogueKeepsListedModelsInOrderWithFixedEffortsOnly()
    {
        var root = JsonSerializer.SerializeToElement(
            new
            {
                models = new object[]
                {
                    new
                    {
                        slug = "sample-large",
                        display_name = "Sample Large",
                        visibility = "list",
                        supported_reasoning_levels = new object[]
                        {
                            new { effort = "high" },
                            new { effort = "ultra" },
                            new { effort = "low" },
                            new { effort = "persistent" },
                        },
                    },
                    new { slug = "hidden-model", visibility = "hide" },
                    new
                    {
                        slug = "sample-mini",
                        display_name = "",
                        visibility = "list",
                        supported_reasoning_levels = new[] { "minimal", "medium" },
                    },
                },
            }
        );
        var models = ChatGptCatalog.Parse(root);
        Assert.Equal(["sample-large", "sample-mini"], models.Select(model => model.Id));
        Assert.Equal(["low", "high"], models[0].Efforts);
        Assert.Equal(["minimal", "medium"], models[1].Efforts);
        Assert.Equal(("Sample Large", "sample-mini"), (models[0].Title, models[1].Title));
        Assert.Throws<InvalidOperationException>(() =>
            ChatGptCatalog.Parse(
                JsonSerializer.SerializeToElement(
                    new { models = new[] { new { slug = "bad slug", visibility = "list" } } }
                )
            )
        );
    }

    [Fact]
    public async Task ASlowResponseIsATimeoutButTheCallersCancellationIsNot()
    {
        using var client = new HttpClient(new Stall());
        var responses = new ChatGptResponses(client);
        Task<string> Create(TimeSpan deadline, CancellationToken ct) =>
            responses.Create(
                "fixture-token",
                "sample-model",
                "high",
                "Sort the sample.",
                "Synthetic text.",
                "sample",
                new JsonObject { ["type"] = "object" },
                deadline,
                ct
            );

        var timeout = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Create(TimeSpan.FromMilliseconds(50), CancellationToken.None)
        );
        Assert.Equal(("chatgpt_timeout", 504), (timeout.Message, timeout.Status));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Create(TimeSpan.FromSeconds(30), cancelled.Token)
        );
    }

    [Fact]
    public async Task AStreamWithoutAContentTypeStillReportsItsError()
    {
        var events =
            Event(
                new
                {
                    type = "response.created",
                    response = new { id = "resp_sample", status = "in_progress" },
                }
            )
            + Event(
                new { type = "error", error = new { code = "subscription_sharing_usage_limit_exceeded" } }
            );
        Task<string> Create(string? media)
        {
            var content = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(events));
            if (media != null)
            {
                content.Headers.ContentType = new(media);
            }
            var responses = new ChatGptResponses(new HttpClient(new Fixed(content)));
            return responses.Create(
                "fixture-token",
                "sample-model",
                "low",
                "Sort the sample.",
                "Synthetic text.",
                "sample",
                new JsonObject { ["type"] = "object" },
                TimeSpan.FromSeconds(5),
                CancellationToken.None
            );
        }

        foreach (var media in new[] { null, "text/event-stream" })
        {
            var quota = await Assert.ThrowsAsync<ApiErrorException>(() => Create(media));
            Assert.Equal(("chatgpt_quota", 429), (quota.Message, quota.Status));
        }
        var other = await Assert.ThrowsAsync<ApiErrorException>(() => Create("application/json"));
        Assert.Equal("chatgpt_outcome_unknown", other.Message);
    }

    private sealed class Fixed(HttpContent content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = content });
    }

    private sealed class Stall : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage();
        }
    }
}
