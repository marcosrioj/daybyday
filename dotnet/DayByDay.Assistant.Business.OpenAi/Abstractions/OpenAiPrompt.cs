using System.Text.Json.Nodes;

namespace DayByDay.Assistant.Business.OpenAi.Abstractions;

// Instructions are constant per feature. Input carries untrusted content for one decision.
public sealed record OpenAiPrompt(
    OpenAiUse Use,
    string Instructions,
    string Input,
    string SchemaName,
    JsonObject Schema
)
{
    // Joins the wrapped source lines of instructions. A blank line starts a new line of the prompt.
    public static string Flow(string text) =>
        string.Join(
            '\n',
            text.ReplaceLineEndings("\n")
                .Split("\n\n")
                .Select(line => string.Join(' ', line.Split('\n').Select(part => part.Trim())))
        );
}
