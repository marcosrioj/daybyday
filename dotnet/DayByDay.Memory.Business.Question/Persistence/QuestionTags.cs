using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Memory.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Memory.Business.Question.Persistence;

internal static class QuestionTags
{
    public static async Task Assign(
        MemoryDbContext db,
        QuestionEntry entry,
        string[] names,
        CancellationToken ct
    )
    {
        if (names.Length == 0)
        {
            return;
        }

        var existing = await db
            .Tags.Where(tag => names.Contains(tag.Name))
            .ToDictionaryAsync(tag => tag.Name, ct);
        Link(entry, names, existing);
    }

    // Names are already normalized and unique. EF tracks existing tags and inserts only new ones.
    internal static void Link(QuestionEntry entry, string[] names, IReadOnlyDictionary<string, Tag> existing)
    {
        for (var position = 0; position < names.Length; position++)
        {
            var name = names[position];
            var tag = existing.GetValueOrDefault(name)
                ?? new Tag
                {
                    Id = Guid.NewGuid(),
                    UserId = entry.UserId,
                    Name = name,
                };
            entry.QuestionTags.Add(
                new QuestionTag
                {
                    QuestionId = entry.Id,
                    Tag = tag,
                    TagId = tag.Id,
                    Position = position,
                }
            );
        }
    }

    public static async Task RemoveUnused(MemoryDbContext db, Guid[] previous, CancellationToken ct)
    {
        if (previous.Length > 0)
        {
            await db
                .Tags.Where(tag => previous.Contains(tag.Id) && !tag.QuestionTags.Any())
                .ExecuteDeleteAsync(ct);
        }
    }
}
