using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Limits and checks of a file attached to a task, an event or a question.
internal static class AttachmentRules
{
    public const int MaxPerRecord = 20;
    public const string Question = "question";

    public static string Kind(string kind) =>
        kind is "task" or "event" or Question
            ? kind
            : throw TaskFilter.Invalid("kind", "Use task, event or question.");

    public static string FileName(string? name)
    {
        var value = name?.Trim() ?? "";
        if (
            value.Length is < 1 or > 255
            || value.Any(c => char.IsControl(c) || c is '/' or '\\' or '"')
            || value is "." or ".."
        )
        {
            throw Invalid("fileName", "Use a name of 1 to 255 characters without slashes or quotes.");
        }
        return value;
    }

    public static string ContentType(AttachmentCreateRequestDto file)
    {
        var type = string.IsNullOrWhiteSpace(file.ContentType)
            ? file.Text != null
                ? "text/plain; charset=utf-8"
                : "application/octet-stream"
            : file.ContentType.Trim();
        return type.Length <= 255 && !type.Any(char.IsControl)
            ? type
            : throw Invalid("contentType", "Use a media type, such as text/plain.");
    }

    public static byte[] Bytes(AttachmentCreateRequestDto file)
    {
        if ((file.Text == null) == (file.ContentBase64 == null))
        {
            throw Invalid("contentBase64", "Send either text or contentBase64.");
        }
        byte[] content;
        try
        {
            content =
                file.Text != null
                    ? Encoding.UTF8.GetBytes(file.Text)
                    : Convert.FromBase64String(file.ContentBase64!);
        }
        catch (FormatException)
        {
            throw Invalid("contentBase64", "Use standard base64.");
        }
        return content.Length is >= 1 and <= PlanningLimits.MaxAttachmentBytes
            ? content
            : throw Invalid("contentBase64", $"A file holds 1 to {PlanningLimits.MaxAttachmentBytes} bytes.");
    }

    public static ApiErrorException Invalid(string field, string reason) =>
        ApiErrorException.Rejected("invalid_attachment", field, reason);
}
