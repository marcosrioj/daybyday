using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface IAttachmentService
{
    Task<string> Add(string kind, string ownerId, AttachmentCreateRequestDto file, CancellationToken ct);
    Task<AttachmentDto[]> List(string kind, string ownerId, CancellationToken ct);
    Task<AttachmentContentDto> Read(string attachmentId, CancellationToken ct);
    Task<bool> Delete(string attachmentId, CancellationToken ct);
}
