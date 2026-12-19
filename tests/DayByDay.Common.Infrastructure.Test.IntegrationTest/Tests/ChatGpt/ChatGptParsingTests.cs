using System.Text.Json;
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
}
