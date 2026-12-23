using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface IAttachmentService
{
    Task<string> Add(string kind, string ownerId, AttachmentCreateRequestDto file, CancellationToken ct);
    Task<AttachmentDto[]> List(string kind, string ownerId, CancellationToken ct);

    // missingScope is the permission that a file of a question needs and the caller does not hold.
    Task<AttachmentContentDto> Read(string attachmentId, string? missingScope, CancellationToken ct);
    Task<bool> Delete(string attachmentId, string? missingScope, CancellationToken ct);
}
