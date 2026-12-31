using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.OpenAi;

internal sealed class SyntheticResponses : HttpMessageHandler
{
    public string Answer { get; init; } = """{"ok":true}""";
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
                            content = new[] { new { type = "output_text", text = Answer } },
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
