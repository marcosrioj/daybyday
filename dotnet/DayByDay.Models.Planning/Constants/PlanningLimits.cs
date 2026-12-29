namespace DayByDay.Models.Planning.Constants;

// Shared by validation, the HTTP routes and the MCP body check. A route that names none of the request bounds accepts
// the 64 KiB of the host.
public static class PlanningLimits
{
    // One file of a task, an event or a question.
    public const int MaxAttachmentBytes = 10 * 1024 * 1024;

    // A file travels as base64 in a JSON body, which adds about a third.
    public const int MaxAttachmentRequestBytes = 16 * 1024 * 1024;

    // A description holds 200,000 characters of up to six bytes each in escaped JSON. A batch shares this bound.
    public const int MaxRecordRequestBytes = 2 * 1024 * 1024;

    // The tasks and events that one read by ID returns.
    public const int MaxRecords = 1_000;
}
