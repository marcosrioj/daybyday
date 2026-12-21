namespace DayByDay.Models.Planning.Dtos.Planner;

// Send exactly one of Text (UTF-8) or ContentBase64 (standard base64). A file may hold up to 10 MiB.
public sealed record AttachmentCreateRequestDto(
    string FileName,
    string? ContentType = null,
    string? Text = null,
    string? ContentBase64 = null
);
