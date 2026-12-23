using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetAttachment;

internal sealed class GetAttachmentQueryHandler(
    TaskStore store,
    AttachmentStore attachments,
    IObjectStore files
) : IRequestHandler<GetAttachmentQuery, AttachmentContentDto>
{
    public async Task<AttachmentContentDto> Handle(GetAttachmentQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var row = await attachments.Find(db, query.AttachmentId, query.MissingScope, ct);
        var content = await files.Get(row.StorageKey, ct);
        // A file that is gone or no longer matches its hash is reported, never returned as if it were whole.
        if (
            content == null
            || content.Length != row.SizeBytes
            || Convert.ToHexStringLower(SHA256.HashData(content)) != row.Sha256
        )
        {
            throw new ApiErrorException("attachment_unavailable", 503);
        }
        return new(AttachmentStore.ToDto(row), Convert.ToBase64String(content));
    }
}
