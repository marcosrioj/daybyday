using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.Configuration;
using DayByDay.Assistant.Business.OpenAi.Extensions;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.OpenAi;

// The host supplies one OpenAI Platform key through its environment. The model and the reasoning level are variables.
public sealed class OpenAiConnectionTests : IDisposable
{
    private const string Key = "sk-proj-SYNTHETIC0000000000000000000wxyz";
    private readonly Provider provider = new();
    private readonly List<ServiceProvider> built = [];

    public void Dispose()
    {
        foreach (var services in built)
        {
            services.Dispose();
        }
    }

    private static readonly OpenAiPrompt Prompt = new(
        "Return JSON.",
        "Synthetic input.",
        "sample_schema",
        new JsonObject { ["type"] = "object" }
    );

    private IOpenAiService Service(OpenAiOptions options)
    {
        var services = new ServiceCollection()
            .AddSingleton(options)
            .AddOpenAiBusiness()
            .AddSingleton(_ => new OpenAiResponses(new HttpClient(provider, false)))
            .BuildServiceProvider();
        built.Add(services);
        return services.CreateScope().ServiceProvider.GetRequiredService<IOpenAiService>();
    }

    private static async Task<string> Failure(Func<Task> action) =>
        (await Assert.ThrowsAsync<ApiErrorException>(action)).Message;

    [Fact]
    public void TheKeyComesFromTheEnvironmentAndAnEmptyValueCountsAsMissing()
    {
        var variables = new EnvironmentVariables(name => name == "ENV_OPENAI_MODEL" ? " sample-mini " : "");
        var before = Environment.GetEnvironmentVariable("ENV_OPENAI_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("ENV_OPENAI_API_KEY", $"  {Key} ");
            Assert.Equal(new OpenAiOptions(Key, "sample-mini", null), OpenAiOptions.From(variables));
            Assert.Equal(
                "openai_model_required",
                OpenAiOptions.From(new EnvironmentVariables(_ => "")).Problem
            );
            Environment.SetEnvironmentVariable("ENV_OPENAI_API_KEY", "   ");
            Assert.Equal("openai_key_required", OpenAiOptions.From(variables).Problem);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ENV_OPENAI_API_KEY", before);
        }
    }

    [Theory]
    [InlineData("low", "low")]
    [InlineData(" XHIGH ", "xhigh")]
    [InlineData("none", "none")]
    [InlineData(null, null)]
    [InlineData("", null)]
    // Not an effort for one request, so it is ignored like any value that is not valid for its variable.
    [InlineData("ultra", null)]
    public void TheReasoningLevelComesFromTheVariable(string? value, string? effort)
    {
        var variables = new EnvironmentVariables(name => name == "ENV_OPENAI_REASONING" ? value : null);
        Assert.Equal(effort, OpenAiOptions.From(variables).Effort);
    }

    [Fact]
    public async Task StatusNamesWhatTheHostIsMissingAndNeverCarriesTheKey()
    {
        var ready = await Service(new OpenAiOptions(Key, "sample-mini", "low")).Status(default);
        Assert.Equal(
            (true, (string?)null, "sample-mini", "low"),
            (ready.Ready, ready.Problem, ready.Model, ready.Effort)
        );
        Assert.DoesNotContain(Key, System.Text.Json.JsonSerializer.Serialize(ready));

        (OpenAiOptions Options, string Problem)[] cases =
        [
            (new OpenAiOptions(null, "sample-mini", null), "openai_key_required"),
            (new OpenAiOptions(Key, null, null), "openai_model_required"),
            (new OpenAiOptions(null, null, null), "openai_key_required"),
        ];
        foreach (var (options, problem) in cases)
        {
            var status = await Service(options).Status(default);
            Assert.Equal((false, problem), (status.Ready, status.Problem));
            // A request that cannot be sent never reaches OpenAI.
            Assert.Equal(problem, await Failure(() => Service(options).Respond(Prompt, default)));
        }
        Assert.Equal(0, provider.Calls);
        Assert.DoesNotContain(Key, new OpenAiOptions(Key, "sample-mini", null).ToString());
    }

    [Fact]
    public async Task EveryRequestUsesTheHostsKeyAndStaysStrict()
    {
        var service = Service(new OpenAiOptions(Key, "sample-mini", "low"));
        Assert.Equal("""{"ok":true}""", await service.Respond(Prompt, default));
        var body = provider.LastBody!;
        Assert.Equal("sample-mini", body["model"]!.GetValue<string>());
        Assert.Equal("low", body["reasoning"]!["effort"]!.GetValue<string>());
        Assert.False(body["store"]!.GetValue<bool>());
        Assert.True(body["stream"]!.GetValue<bool>());
        Assert.True(body["text"]!["format"]!["strict"]!.GetValue<bool>());
        Assert.Equal("sample_schema", body["text"]!["format"]!["name"]!.GetValue<string>());
        Assert.Equal($"Bearer {Key}", provider.LastAuthorization);
        Assert.Equal("https://api.openai.com/v1/responses", provider.LastUrl);

        // Without a reasoning level the request leaves the choice to the model.
        await Service(new OpenAiOptions(Key, "sample-mini", null)).Respond(Prompt, default);
        Assert.Null(provider.LastBody!["reasoning"]);
    }

    [Fact]
    public async Task OpenAiFailuresBecomeStableCodesWithoutProviderText()
    {
        var service = Service(new OpenAiOptions(Key, "sample-mini", null));
        (HttpStatusCode Status, string Code)[] cases =
        [
            (HttpStatusCode.Unauthorized, "openai_key_invalid"),
            (HttpStatusCode.Forbidden, "openai_key_denied"),
            (HttpStatusCode.TooManyRequests, "openai_quota"),
            (HttpStatusCode.BadRequest, "openai_rejected"),
            (HttpStatusCode.BadGateway, "openai_unavailable"),
        ];
        foreach (var (status, code) in cases)
        {
            provider.Reject = status;
            var failure = await Assert.ThrowsAsync<ApiErrorException>(() => service.Respond(Prompt, default));
            Assert.Equal(code, failure.Message);
            Assert.DoesNotContain(Key, failure.Message);
        }
        provider.Reject = null;
        Assert.Equal("""{"ok":true}""", await service.Respond(Prompt, default));
    }

    private sealed class Provider : HttpMessageHandler
    {
        public JsonNode? LastBody { get; private set; }
        public string? LastAuthorization { get; private set; }
        public string? LastUrl { get; private set; }
        public int Calls { get; private set; }
        public HttpStatusCode? Reject { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Calls++;
            LastUrl = request.RequestUri!.AbsoluteUri;
            LastAuthorization = request.Headers.Authorization!.ToString();
            LastBody = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct));
            if (Reject is { } status)
            {
                return new HttpResponseMessage(status)
                {
                    Content = JsonContent.Create(new { error = new { message = "synthetic provider text" } }),
                };
            }
            var completed = System.Text.Json.JsonSerializer.Serialize(
                new
                {
                    type = "response.completed",
                    response = new
                    {
                        status = "completed",
                        output = new object[]
                        {
                            new
                            {
                                type = "message",
                                role = "assistant",
                                content = new[] { new { type = "output_text", text = """{"ok":true}""" } },
                            },
                        },
                    },
                }
            );
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $"data: {completed}\n\n",
                    System.Text.Encoding.UTF8,
                    "text/event-stream"
                ),
            };
        }
    }
}
