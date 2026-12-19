using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.OpenAi;

public sealed class OpenAiParsingTests
{
    private static readonly OpenAiPrompt Prompt = new(
        "Sort the sample.",
        "Synthetic text.",
        "sample",
        new JsonObject { ["type"] = "object" }
    );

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
        Assert.Equal("""{"decision":"ignore"}""", OpenAiResponses.Parse("chatgpt", streamed));
        Assert.Equal(
            """{"a":1}""",
            OpenAiResponses.Parse(
                "chatgpt",
                Completed(new { type = "reasoning" }, Message("""{"a":1}""")).TrimEnd('\n')
            )
        );

        (string Events, string Code)[] failures =
        [
            ("", "openai_outcome_unknown"),
            (Event(new { type = "response.output_text.delta", delta = "{}" }), "openai_outcome_unknown"),
            ("data: {not json\n\n", "openai_outcome_unknown"),
            (Event(new { type = "response.incomplete" }), "openai_incomplete"),
            (Event(new { type = "response.refusal.done" }), "openai_refused"),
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
            (Event(new { type = "error", code = "server_error" }), "openai_unavailable"),
            (Event(new { type = "error", code = "unexpected_failure" }), "openai_failed"),
            (Completed(Message("[1]")), "openai_invalid_output"),
            (Completed(Message("not json")), "openai_invalid_output"),
            (Completed(Message("{}"), Message("{}")), "openai_invalid_output"),
            (Completed(), "openai_invalid_output"),
        ];
        foreach (var (events, code) in failures)
        {
            Assert.Equal(
                code,
                Assert.Throws<ApiErrorException>(() => OpenAiResponses.Parse("chatgpt", events)).Message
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
        var responses = new OpenAiResponses(client);
        Task<string> Create(TimeSpan deadline, CancellationToken ct) =>
            responses.Create(
                new OpenAiConnection("chatgpt", "fixture-token"),
                "sample-model",
                "high",
                Prompt,
                deadline,
                ct
            );

        var timeout = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Create(TimeSpan.FromMilliseconds(50), CancellationToken.None)
        );
        Assert.Equal(("openai_timeout", 504), (timeout.Message, timeout.Status));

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
            var responses = new OpenAiResponses(new HttpClient(new Fixed(content)));
            return responses.Create(
                new OpenAiConnection("chatgpt", "fixture-token"),
                "sample-model",
                "low",
                Prompt,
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
        Assert.Equal("openai_outcome_unknown", other.Message);
    }

    [Fact]
    public void FailuresNameTheConnectionThatMustChange()
    {
        (string Provider, int Status, string Code, int Http)[] cases =
        [
            ("chatgpt", 401, "chatgpt_reconnect", 503),
            ("platform", 401, "openai_key_invalid", 422),
            ("chatgpt", 403, "chatgpt_plan_disabled", 422),
            ("platform", 403, "openai_key_denied", 422),
            ("chatgpt", 429, "chatgpt_quota", 429),
            ("platform", 429, "openai_quota", 429),
            ("platform", 400, "openai_rejected", 422),
            ("platform", 502, "openai_unavailable", 503),
        ];
        foreach (var (provider, status, code, http) in cases)
        {
            var failure = OpenAiResponses.Failure(provider, (System.Net.HttpStatusCode)status);
            Assert.Equal((code, http), (failure.Message, failure.Status));
        }
        Assert.Equal("openai_quota", OpenAiResponses.Streamed("platform", "insufficient_quota").Message);
        Assert.Equal("chatgpt_quota", OpenAiResponses.Streamed("chatgpt", "rate_limit_exceeded").Message);
        Assert.Equal(
            "chatgpt_quota",
            OpenAiResponses.Streamed("platform", "subscription_sharing_usage_limit_exceeded").Message
        );
    }

    [Fact]
    public void PlatformListKeepsTextModelsNewestFirst()
    {
        var root = JsonSerializer.SerializeToElement(
            new
            {
                data = new object[]
                {
                    new { id = "gpt-4o-sample", created = 100 },
                    new { id = "gpt-9-sample", created = 300 },
                    new { id = "gpt-9-sample-mini", created = 300 },
                    new { id = "o9-sample", created = 200 },
                    new { id = "gpt-9-sample-chat", created = 250 },
                    new { id = "gpt-9-sample-2026-01-01", created = 290 },
                    new { id = "gpt-9-sample-audio", created = 400 },
                    new { id = "gpt-9-sample-transcribe", created = 400 },
                    new { id = "text-embedding-sample", created = 400 },
                    new { id = "gpt-3.5-turbo", created = 50 },
                    new { id = "gpt-4", created = 60 },
                    new { id = "gpt-4-turbo", created = 70 },
                    new { id = "dall-e-sample", created = 400 },
                },
            }
        );
        var models = PlatformCatalog.Parse(root);
        Assert.Equal(
            ["gpt-9-sample", "gpt-9-sample-mini", "gpt-9-sample-chat", "o9-sample", "gpt-4o-sample"],
            models.Select(model => model.Id)
        );
        Assert.Equal(OpenAiApi.Efforts, models[0].Efforts);
        Assert.Equal(OpenAiApi.Efforts, models[3].Efforts);
        Assert.Empty(models[2].Efforts);
        Assert.Empty(models[4].Efforts);
        Assert.Equal("gpt-9-sample", models[0].Title);
        Assert.Throws<InvalidOperationException>(() =>
            PlatformCatalog.Parse(
                JsonSerializer.SerializeToElement(new { data = new[] { new { id = "bad id" } } })
            )
        );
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
