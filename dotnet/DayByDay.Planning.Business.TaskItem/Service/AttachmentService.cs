using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.AddAttachment;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteAttachment;
using DayByDay.Planning.Business.TaskItem.Queries.GetAttachment;
using DayByDay.Planning.Business.TaskItem.Queries.GetAttachments;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class AttachmentService(ISender sender) : IAttachmentService
{
    public async Task<string> Add(
        string kind,
        string ownerId,
        AttachmentCreateRequestDto file,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(file);
        using var activity = FeatureTelemetry.Start("Attachments.Add");
        return await sender.Send(new AddAttachmentCommand(kind, ownerId, file), ct);
    }

    public async Task<AttachmentDto[]> List(string kind, string ownerId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Attachments.List");
        return await sender.Send(new GetAttachmentsQuery(kind, ownerId), ct);
    }

    public async Task<AttachmentContentDto> Read(
        string attachmentId,
        string? missingScope,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Attachments.Read");
        return await sender.Send(new GetAttachmentQuery(attachmentId, missingScope), ct);
    }

    public async Task<bool> Delete(string attachmentId, string? missingScope, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Attachments.Delete");
        return await sender.Send(new DeleteAttachmentCommand(attachmentId, missingScope), ct);
    }
}
