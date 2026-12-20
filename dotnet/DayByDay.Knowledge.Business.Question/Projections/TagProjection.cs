using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Models.Knowledge.Dtos.Question;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Projections;

internal static class TagProjection
{
    // One statement captures the name and exact membership at the same point in time.
    // Only a write retains the IDs for the affected questions' history entries.
    public static async Task<QuestionTagDetailDto> Read(
        KnowledgeDbContext db,
        Guid id,
        CancellationToken ct,
        List<Guid>? affected = null
    )
    {
        var links = db
            .QuestionTags.AsNoTracking()
            .Where(link => link.TagId == id)
            .OrderBy(link => link.QuestionId)
            .Select(link => new
            {
                link.Tag.Name,
                link.QuestionId,
                link.Question.Version,
            });

        using var revision = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        revision.AppendData(id.ToByteArray());
        string? name = null;
        var count = 0;
        var member = new byte[20];
        await foreach (var link in links.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (name == null)
            {
                name = link.Name;
                revision.AppendData(Encoding.UTF8.GetBytes(name));
            }
            link.QuestionId.TryWriteBytes(member);
            BinaryPrimitives.WriteInt32LittleEndian(member.AsSpan(16), link.Version);
            revision.AppendData(member);
            affected?.Add(link.QuestionId);
            count++;
        }
        if (name == null)
        {
            throw new ApiErrorException("tag_not_found", 404);
        }
        return new(id, name, count, Convert.ToHexStringLower(revision.GetHashAndReset()));
    }
}
