using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.OpenAi;

public sealed class OpenAiParsingTests
{
    private static readonly OpenAiPrompt Prompt = new(
        OpenAiUse.Email,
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
        Assert.Equal("""{"decision":"ignore"}""", OpenAiResponses.Parse(streamed));
        Assert.Equal(
            """{"a":1}""",
            OpenAiResponses.Parse(Completed(new { type = "reasoning" }, Message("""{"a":1}""")).TrimEnd('\n'))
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
                        response = new { error = new { code = "insufficient_quota" } },
                    }
                ),
                "openai_quota"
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
            Assert.Equal(code, Assert.Throws<ApiErrorException>(() => OpenAiResponses.Parse(events)).Message);
        }
    }

    [Fact]
    public async Task ASlowResponseIsATimeoutButTheCallersCancellationIsNot()
    {
        using var client = new HttpClient(new Stall());
        var responses = new OpenAiResponses(client);
        Task<string> Create(TimeSpan deadline, CancellationToken ct) =>
            responses.Create("fixture-token", "sample-model", "high", Prompt, deadline, ct);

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
            ) + Event(new { type = "error", error = new { code = "rate_limit_exceeded" } });
        Task<string> Create(string? media)
        {
            var content = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(events));
            if (media != null)
            {
                content.Headers.ContentType = new(media);
            }
            var responses = new OpenAiResponses(new HttpClient(new Fixed(content)));
            return responses.Create(
                "fixture-token",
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
            Assert.Equal(("openai_quota", 429), (quota.Message, quota.Status));
        }
        var other = await Assert.ThrowsAsync<ApiErrorException>(() => Create("application/json"));
        Assert.Equal("openai_outcome_unknown", other.Message);
    }

    [Fact]
    public void FailuresNameTheStepThatMustChange()
    {
        (int Status, string Code, int Http)[] cases =
        [
            (401, "openai_key_invalid", 422),
            (403, "openai_key_denied", 422),
            (429, "openai_quota", 429),
            (400, "openai_rejected", 422),
            (502, "openai_unavailable", 503),
        ];
        foreach (var (status, code, http) in cases)
        {
            var failure = OpenAiResponses.Failure((System.Net.HttpStatusCode)status);
            Assert.Equal((code, http), (failure.Message, failure.Status));
        }
        Assert.Equal("openai_quota", OpenAiResponses.Streamed("insufficient_quota").Message);
        Assert.Equal("openai_quota", OpenAiResponses.Streamed("rate_limit_exceeded").Message);
        Assert.Equal("openai_unavailable", OpenAiResponses.Streamed("server_error").Message);
        Assert.Equal("openai_failed", OpenAiResponses.Streamed("anything_else").Message);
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
